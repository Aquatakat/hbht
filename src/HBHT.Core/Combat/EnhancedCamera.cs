using System.Globalization;
using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Magic;
using HBHT.Core.Movement;

namespace HBHT.Core.Combat;

/// <summary>
/// Camera: Enhanced, a battle's camera for turns played the original's way (docs/systems/cameras.md, "The enhanced battle camera"). It runs
/// on top of the original's (<see cref="CombatCamera"/>), which goes on moving its own camera underneath, and shows a shot of its own: in
/// the player's turn low over the character's shoulder at the enemy it heads for, orbiting its pack with them, or with none ahead trailing
/// them on a leash, its aim leading them, all of it following a point drawn smoothly after them; once anyone acts, one shot holding all of
/// it, planned as it acts, an AI's walk or flight shown from near where it ends, turning after the walker; an arrow, a throw or a spell
/// at someone further off, or a spell at an ally, as two shots, the loosing and the hit, each target a spell lands on close; in aiming the reticle in the middle, a spell's targets with some of its reach, an area from above,
/// its ring down to the conversation box, or a blow's the shot that already holds it, panned to rather than cut to; and the original's
/// again once the player turns the camera themselves, until they aim. Every shot is taken from the side of the battle's vantage (<see cref="Vantage"/>), and no one is framed
/// under the conversation box. It moves to each shot with its acceleration capped, not its speed (<see cref="CappedMotion"/>), trailing a
/// moving goal rather than overshooting it, quicker while the character is out of view, and cuts a long way, but never while the player
/// walks the character.
/// </summary>
/// <remarks>
/// The shot it shows is the battle's camera (<see cref="Battle.Camera"/>), so the stick and the aim are read against what the player
/// sees. It only reads the battle and draws no random numbers, so no rule's outcome changes but by the player's own stick.
/// </remarks>
public sealed partial class EnhancedCamera
{
    private CappedMotion? _motion;
    private ShotFinder? _finder;
    private Physics.CollisionWorld? _world;
    private readonly List<ShotSubject> _subjects = [];
    private readonly List<TargetCandidate> _candidates = [];
    private readonly List<Combatant> _acted = [];
    private readonly List<ScreenSide> _pairs = [];

    /// <summary>The target's pack over the shoulder, each as far as it's held (<see cref="CameraTuning.PackFade"/>).</summary>
    private readonly List<(Combatant Who, float Held)> _pack = [];
    private readonly TargetCone _cone = new();

    /// <summary>The turn it last saw begin, and the state it last saw.</summary>
    private Combatant? _turnOf;

    /// <summary>Whose turn it last stepped in: the battle's follow camera takes a turn only once this camera has opened it.</summary>
    public Combatant? TurnOf => _turnOf;

    private CombatState? _stateWas;

    /// <summary>The framing held, of the player's turn or of a spell's aim: its turn from straight over the shoulder, and its pitch.</summary>
    private (float Offset, float Pitch)? _framing;

    /// <summary>What the framing aims at and how far it may stand: over the shoulder, near the character; else the subjects' middle.</summary>
    private (Vector3? Aim, float? Most) _frameBy;

    /// <summary>What a spell's aim's framing was found for: the cursor, how many are selected, and whether its reach is shown.</summary>
    private (Combatant? Cursor, int Selected, bool Reach)? _spellAim;

    private int _sinceDecide;

    /// <summary>What's put on the original's shot to clear its sight lines, and how many looks in a row it has been clear without it.</summary>
    private (float Yaw, float Pitch, float Scale)? _correction;

    private int _clear;

    /// <summary>The aim being framed: its state, who aims, and the yaw the view had as it began.</summary>
    private (CombatState State, Combatant Who, float Yaw)? _aiming;

    /// <summary>An action's shot, once it's under way.</summary>
    private (Combatant Who, Shot Shot)? _plan;

    /// <summary>An AI whose walk the shot shown served as it began, so it's played in the plan kept rather than from near where it ends.</summary>
    private Combatant? _walkServed;

    /// <summary>The shot held once nothing is left to act.</summary>
    private Shot? _ended;

    /// <summary>Whether Start Early's director held the shot last tick.</summary>
    private bool _wasHolding;

    /// <summary>Whether the shot is held as it was because the character stands (<see cref="TurnShot"/>).</summary>
    private bool _standHeld;

    /// <summary>Whether this tick is the opening's hold as the character first moves, its goal the opening's pose as it is.</summary>
    private bool _heldMoving;

    /// <summary>How many ticks in a row the character has stood still in their turn, where they were, and the shot held while they do.</summary>
    private (int Ticks, Vector3 At, Shot? Shot) _stood;

    /// <summary>Where an action's body has stood and been going as its shot was planned, which a plan made again keeps in view.</summary>
    private readonly List<ShotSubject> _shown = [];

    /// <summary>How many of the action's subjects its plan couldn't hold.</summary>
    private int _planMissed;

    /// <summary>
    /// An action at someone further off under way: who looses at whom, whether the camera has cut to the hit, the ticks since a spell's
    /// visual started, and the shot held.
    /// </summary>
    private (Combatant Who, Combatant At, bool Hit, int Loosed, int Shown, Shot Shot)? _volley;

    /// <summary>The goal is cut to this tick, not moved to: the loosing, or the hit.</summary>
    private bool _cutNow;

    /// <summary>
    /// The point the shot follows whoever's turn it is by (<see cref="FollowPoint"/>), and whose: the shot is carried with it as they walk
    /// in the player's turn or an action, so their stride doesn't jolt the view.
    /// </summary>
    private readonly FollowPoint _follow = new();

    private Combatant? _followOf;

    /// <summary>Whether this tick's shot is carried with an action's walker (<see cref="ActionShot"/>), as the player's turn's is with the character.</summary>
    private bool _tracking;

    /// <summary>A pan under way, into an aim, about one or back from one: the state it's for, the shot it left, and its ticks done and in all.</summary>
    private (CombatState State, Shot From, int Done, int Ticks, (Vector3 Aim, float Yaw, float Pitch, float Distance) Speed)? _pan;

    /// <summary>The shot an aim at a blow keeps, and the body under the cursor it was found for (<see cref="BlowAim"/>).</summary>
    private (Combatant Cursor, Shot Shot)? _blowAim;

    /// <summary>
    /// A blow aim's base: the shot it was entered with (or found afresh), before any lean; every lean is made from it, so a target change
    /// re-leans from it rather than from the last lean (<see cref="BlowAim"/>).
    /// </summary>
    private (Shot Shot, bool Lean)? _blowBase;

    /// <summary>The shot each body under the cursor has had through this blow aim, so going back to one returns its shot.</summary>
    private readonly Dictionary<Combatant, Shot> _blowShots = [];

    /// <summary>The kept blow aim's lean toward the body under the cursor: from, to, and the ticks of it done.</summary>
    private (Shot From, Shot To, int Done)? _blowLean;

    /// <summary>The target the shot over the shoulder looked at last tick and the yaw over the shoulder at it; how far the view turns with it this tick.</summary>
    private (Combatant Target, float Behind)? _behind;

    /// <summary>How far the shot was turned with the way over the shoulder the last tick, radians: its speed, whose change is capped.</summary>
    private float _carried;

    /// <summary>
    /// A swing under way (<see cref="CameraTuning.SwingTime"/>): over the shoulder onto <see cref="_framingTo"/>, or with no enemy ahead
    /// onto a view cleared of what hides the character; how far it turns, pitches and draws back in all, and its ticks done and in all.
    /// </summary>
    private (Vector3 By, int Done, int Ticks)? _swing;

    /// <summary>How far the swing turned the shot the last tick, radians: its speed, which the orbit or the leash takes on if it's left.</summary>
    private float _swung;

    /// <summary>Why the framing held over the shoulder was found again, for the overlay (<see cref="CameraIntent.Swung"/>).</summary>
    private string? _framedWhy;

    /// <summary>How many ticks in a row the framing held over the shoulder has hidden the character or the target (<see cref="CameraTuning.HiddenPatience"/>).</summary>
    private int _hiddenFor;

    /// <summary>How far the shot was turned by itself over the shoulder or on its leash the last tick, radians, the two together.</summary>
    private float _lastTurn;

    /// <summary>The goal the player's turn's shot glides on (<see cref="ShotGlide"/>), and whether it did last tick.</summary>
    private readonly ShotGlide _glide = new();

    private bool _glided;

    /// <summary>The aim's lead from the character in their turn, and how fast it changes (<see cref="LeadBy"/>).</summary>
    private (Vector3 At, Vector3 Speed)? _leadBy;

    /// <summary>The turn the shot's carried by while gliding, radians a tick, and how fast that changes (<see cref="CameraTuning.TurnSmoothing"/>).</summary>
    private float _turnRate, _turnRateSpeed;

    /// <summary>How many ticks the target over the shoulder has been let go, with none in its place (<see cref="CameraTuning.TrailAfter"/>).</summary>
    private int _letGo;

    /// <summary>How far the shot over the shoulder stands back, which comes in only slowly (<see cref="CameraTuning.ZoomInTime"/>).</summary>
    private float? _shoulderDistance;

    /// <summary>Whether the player's turn under way hasn't yet had its opening: the first, which never keeps the shot shown.</summary>
    private bool _openFresh;

    /// <summary>
    /// A turn of the player's opened, or come back to, this tick: the character's shot found afresh, the shot shown (where it was headed),
    /// what that was, whether it's the turn's first opening, and whether the shot shown was kept. For the measures; null on other ticks.
    /// </summary>
    public TurnOpening? Opened { get; private set; }

    /// <summary>
    /// Under <see cref="CameraTuning.Planner"/>, the turn's opening shot (docs/battle-camera-design.md, section 11): given the character
    /// and the pose shown, the pose a turn's first opening cuts to in place of its own; null keeps its own. Set by the director.
    /// </summary>
    public Func<Combatant, Shot, Shot, (Shot Pose, bool Keep)?>? Opener { get; set; }

    /// <summary>
    /// Whether a turn of the player's opens this tick, begun or come back to from a menu or an aim: the one tick of it that may cut.
    /// </summary>
    public bool Entering { get; private set; }

    /// <summary>An AI's walk as it's shown (<see cref="WalkShot"/>), from its start.</summary>
    private Walk? _walk;

    /// <summary>The walk's shot last tick and this, which the camera is carried along between.</summary>
    private (Shot From, Shot To)? _walkMoved;

    /// <summary>The subjects of a walk's end and of its start, as it's planned.</summary>
    private readonly List<ShotSubject> _ends = [];
    private readonly List<ShotSubject> _starts = [];

    /// <summary>
    /// An AI's walk: who walks, from where (the point that follows them) to where, the eye the shot ends from and what it ends aimed at,
    /// the share of the walk the eye moves with (<see cref="CameraTuning.WalkPan"/>), how long its rail is (<see cref="_rail"/>), how far
    /// along it the shot is and how fast it goes on, how far along the walker was measured and how fast, its shot last tick, and whether
    /// they've stopped, its end framed again round where they stand.
    /// </summary>
    private readonly record struct Walk(Combatant Who, Vector3 From, Vector3 To, Vector3 EyeEnd, Vector3 AimEnd, float Share, float Length,
        float Along, float AlongSpeed, float Measured, float MeasuredSpeed, Shot? Last, bool Arrived = false);

    /// <summary>
    /// An AI's walk's rail: the way it goes as it set off, a point every <see cref="RailStep"/>, its corners rounded
    /// (<see cref="CameraTuning.WalkRound"/>), which its shot rides as the walker comes along it.
    /// </summary>
    private readonly List<Vector3> _rail = [];

    private readonly List<Vector3> _railRaw = [];
    private readonly List<Vector2> _corners = [];
    private const float RailStep = 0.25f;

    private float _turnBy;

    /// <summary>
    /// Whether the player's turn has opened, and where the character stood and faced as it did, until they move or turn: till then its
    /// target is held, the one ahead or else the nearest enemy, whom the action before planned toward (<see cref="NextYaw"/>).
    /// </summary>
    private bool _opened;

    /// <summary>The turn's height (<see cref="Height"/>): the pitch and distance it's at, and its opening's.</summary>
    private (float Pitch, float Distance, float OpenPitch, float OpenDistance)? _height;

    private (Vector3 At, Vector2 Heading)? _opening;

    /// <summary>The cut a player's turn opens with, owed since it opened in the director's hold: where the character stood then.</summary>
    private (Vector3 At, Vector2 Heading)? _enterOwed;

    /// <summary>
    /// The shot with no enemy ahead: its yaw, pitch and distance, taken from the shot as the target was lost, its yaw trailing the character
    /// on a leash while its aim leads them.
    /// </summary>
    private (float Yaw, float Pitch, float Distance)? _ahead;

    /// <summary>A new framing over the shoulder being swung onto (<see cref="CameraTuning.SwingTime"/>), rather than stepped to.</summary>
    private (float Offset, float Pitch)? _framingTo;

    /// <summary>
    /// The vantage, its side of the way from the party to the enemies (<see cref="Vantage.Place"/>), the way it was placed for, and how
    /// many of each were on the field last tick.
    /// </summary>
    private Vector2? _vantage;

    private int _vantageSide;
    private Vector2 _vantageLine;

    /// <summary>The middle of the line between the party and the enemies, and its length, as the vantage was placed.</summary>
    private (Vector2 Middle, float Length) _vantageFor;
    private (int Party, int Enemies) _counts;

    /// <summary>The yaw the view has, or the original's before it has started.</summary>
    private float _from;

    /// <summary>What it shows: the battle's camera while it's on.</summary>
    public FollowCamera Camera { get; } = new(default, Vector2.UnitY) { Mode = CameraMode.Interior };

    /// <summary>What it tried to do on its last tick, for the runtime's debug overlay.</summary>
    public CameraIntent Intent { get; } = new();

    /// <summary>Whether this tick's shot was found for subjects of its own, rather than kept or taken whole.</summary>
    private bool _subjectsNew;

    public CameraTuning Tuning { get; set; } = CameraTuning.Default;

    /// <summary>The motion its shot moves by, once it has started.</summary>
    public CappedMotion? Motion => _motion;

    /// <summary>What finds its shots, once it has started.</summary>
    public ShotFinder? Finder => _finder;

    /// <summary>The shot it moved toward this tick, the watch's drift included.</summary>
    public Shot Goal { get; private set; }

    /// <summary>The shot it planned this tick, before the watch's drift turned it: what a shot kept from this tick keeps.</summary>
    public Shot Planned { get; private set; }

    /// <summary>
    /// Whose the camera is (docs/systems/cameras.md, "The camera's mode"): the player's hand on it (<see cref="Released"/>), else
    /// watching (no turn of the player's live, <see cref="Watched"/>), else theirs to control; null without Start Early's director.
    /// </summary>
    public ViewMode? Mode => _directed ? Released ? ViewMode.Hand : Watched ? ViewMode.Watch : ViewMode.Control : null;

    /// <summary>
    /// Set by Start Early's director each tick: whether no turn of the player's is live (open and drawn on the present), whoever's hand
    /// is on the camera. <see cref="Mode"/> is what's asked; this alone only where the hand doesn't matter.
    /// </summary>
    public bool Watched { get; private set; }

    private bool _directed;

    /// <summary>Start Early's director, each tick: whether no turn of the player's is live (<see cref="Watched"/>).</summary>
    public void Direct(bool watched) => (_directed, Watched) = (true, watched);

    /// <summary>
    /// Under Start Early's director, a turn of the player's is drawn but waits to open (<see cref="BattleComposer.Pending"/>): the player
    /// only watches, so the watch's drift goes on over the turn's shot.
    /// </summary>
    public bool TurnPending { get; set; }

    /// <summary>
    /// The pitches an AI's turn and walk are planned at while the player watches (<see cref="CameraTuning.WatchPlannedPitches"/>, liked
    /// at <see cref="CameraTuning.StopPitch"/>), so the shot between the watch's stops sits as low as they do; null, the tuning's own.
    /// </summary>
    private (float[] Tried, float Liked)? PlanPitches => Watched ? (Tuning.WatchPlannedPitches, Tuning.StopPitch) : null;

    /// <summary>
    /// Set by Start Early's director: whether a shot the drift would turn to still sees what it must (the beats it holds). Null, the
    /// camera's own subjects are what it must.
    /// </summary>
    public Func<Shot, bool>? DriftSees { get; set; }

    /// <summary>Whether the watch's drift turned the shot this tick: the player only watches.</summary>
    public bool Watching { get; private set; }

    /// <summary>The drift's rate, radians a second, positive anticlockwise from above (the view panning left).</summary>
    public float DriftRate => _driftRate;

    /// <summary>How far the drift has turned the shot from the one planned, radians.</summary>
    public float DriftAngle => _driftAngle;

    private float _driftRate, _driftAngle, _driftPush, _movePush;
    private bool _pushSpent;

    /// <summary>
    /// The watch's move for the stop featured, the director's choice (<see cref="BattleDirector"/>, docs/systems/cameras.md, "The watch"):
    /// an orbit about the aim, a push in, or a pan with walkers; null outside a stop, where the drift orbits at <see cref="CameraTuning.WatchTurn"/>.
    /// </summary>
    public WatchMove? Move { get; set; }

    /// <summary>The move the drift is making this tick: <see cref="Move"/>, or the orbit a spent push hands over to; null when not watching.</summary>
    public WatchMove? MoveShown { get; private set; }
    private int _driftSign = -1, _driftLooked, _pushLooked, _driftTicks;
    private bool _driftBlocked;

    /// <summary>Whether the drift found its way blocked and eased to rest, till the next shot is planned.</summary>
    public bool DriftBlocked => _driftBlocked;
    private Shot? _driftPlanned, _driftGoal;

    /// <summary>The point it follows whoever's turn it is by (<see cref="CameraTuning.FollowSmoothing"/>), once it has one.</summary>
    public Vector3? FollowAt => _followOf is null ? null : _follow.At;

    /// <summary>That point's velocity, units a second, once it has one.</summary>
    public Vector3? FollowSpeed => _followOf is null ? null : _follow.Speed;

    /// <summary>Whether it's panning, into an aim, about one or back from one (<see cref="CameraTuning.PanTicks"/>).</summary>
    public bool Panning => _pan is not null;

    /// <summary>The player turned the camera in this turn: it shows the original's until they aim or the turn ends.</summary>
    public bool Released { get; private set; }

    /// <summary>Whether its caps were raised this tick past the glide's: the player's hand on it, or an aim following the reticle.</summary>
    public bool Quick { get; private set; }

    /// <summary>Whether the player walks the character this tick: its goal glides (<see cref="CameraTuning.GlideTime"/>), and it never cuts.</summary>
    public bool Walking { get; private set; }

    /// <summary>Whether the player's turn has opened and the character hasn't yet moved or turned: its opening shot is held.</summary>
    public bool Opening => _opened && _opening is not null;

    /// <summary>
    /// Set by Start Early's director while it holds a shot (the outcome hold, <see cref="BattleDirector"/>): what its own shots would cut
    /// or pan to waits, moved to under the caps if the goal it's handed changes.
    /// </summary>
    public bool Holding { get; set; }

    /// <summary>
    /// Set by Start Early's director as it hands back a shot of its own it's keeping (one found or cut to for the beats,
    /// <see cref="BattleDirector"/>) in place of this tick's goal: a cut this camera wanted for its own new shot isn't made, since the
    /// goal isn't that shot. Cut all the same, the camera still on its way to the director's shot jumped what was left of it: the
    /// user's notch of a zoom as a loosing gave way to its hit (Nov 11).
    /// </summary>
    public bool Steady { get; set; }

    /// <summary>Set by Start Early's director for the tick: the goal is one held off for a stop to come (<c>BattleDirector.HoldOff</c>).</summary>
    public bool HeldOff { get; set; }

    /// <summary>
    /// Set by Start Early's director each tick: whether the watch features a stop of its own (docs/systems/cameras.md, "The watch"), so
    /// the goal is the stop's shot, which an AI's walk rail doesn't carry and the drift needn't wait for.
    /// </summary>
    public bool Stopped { get; set; }

    /// <summary>Set by Start Early's director while the watch flies between stops: the aim's acceleration cap for the flight, else null.</summary>
    public float? TravelCap { get; set; }

    /// <summary>
    /// The watch's cap on the turn's and pitch's acceleration while a stop is featured, degrees a second squared, below the turn's own
    /// (<see cref="CameraTuning.StopTurnAcceleration"/>): the turn to a stop reads as a move, not a whip. Null for the turn's own.
    /// </summary>
    public float? TurnCap { get; set; }

    private bool _turnCapped;

    /// <summary>The middle of the pack (or the target) the shot over the shoulder is named for, and the character's facing, as last framed.</summary>
    public Vector3? ShoulderPack { get; private set; }

    public Vector2 ShoulderFacing { get; private set; }

    /// <summary>
    /// The watch's top turn rate about its aim while a stop is featured, degrees a second (<see cref="CameraTuning.StopTurnSpeed"/>),
    /// taken up with <see cref="TurnCap"/>. Null for none.
    /// </summary>
    public float? TurnTop { get; set; }

    /// <summary>Whether a turn at <paramref name="speed"/> with <paramref name="left"/> to go must brake harder than <paramref name="cap"/>.</summary>
    private static bool Braking(float speed, float left, float cap) =>
        speed * left < 0 || speed * speed / (2 * MathF.Max(cap, 1e-4f)) > MathF.Abs(left) * 0.9f && MathF.Abs(speed) > Rad(2);

    /// <summary>
    /// Whether it's showing the first of an action's shots that end on its result: an AI's walk under way, whose end frames whom it acts
    /// on, or a volley's loosing, whose hit is cut to. Start Early's director leaves that action's own result to them rather than
    /// planning toward it.
    /// </summary>
    public bool Staging => _volley is { } volley ? !volley.Hit : _walk is { Arrived: false };

    /// <summary>
    /// Set by Start Early's director for an action drawn with its targets' hits at once (a spell cast at several, in parts,
    /// <see cref="DrawnAction.Parts"/>): its targets. The hit's shot (<see cref="Volley"/>) holds them all rather than one close, and a next
    /// target among them is no new volley. Empty otherwise.
    /// </summary>
    public List<Combatant> Together { get; } = [];

    /// <summary>Whom the player heads for in their turn, its representative target.</summary>
    public Combatant? Target => _cone.Target as Combatant;

    /// <summary>The battle's vantage across the ground, whose side every shot is taken from (<see cref="Vantage"/>); null before the battle has both sides.</summary>
    public Vector2? VantagePoint => _vantage;

    /// <summary>The vantage's side of the way from the party to the enemies: +1 its left, −1 its right, 0 before it's placed (<see cref="Vantage.Place"/>).</summary>
    public int VantageSide => _vantageSide;

    /// <summary>What it's showing, in words.</summary>
    public string Kind { get; private set; } = "";

    /// <summary>How often it has cut rather than moved.</summary>
    public int Cuts { get; private set; }

    /// <summary>Whether this tick cut to a result's shot (a volley's hit): Start Early's director holds it as a result (its outcome hold).</summary>
    public bool HitCut { get; private set; }

    /// <summary>What this tick's shot was found to hold, the character first.</summary>
    public IReadOnlyList<ShotSubject> Subjects => _subjects;

    /// <summary>F3's line.</summary>
    public string Status
    {
        get
        {
            if (_motion is not { } m)
                return "camera: enhanced, not yet started";
            var s = m.Current;
            // Where the field starts, as the overlay's other places are.
            var vantage = _vantage is { } v && (v - (_finder?.Field?.Min ?? Vector2.Zero)) is var at
                ? string.Create(CultureInfo.InvariantCulture, $", vantage ({at.X:F1}, {at.Y:F1})") : "";
            return string.Create(CultureInfo.InvariantCulture,
                $"camera: enhanced, {Kind}{(Target is { } t ? $", target {t.Sheet.Name}" : "")}{(Released ? ", yours" : "")}; " +
                $"yaw {Deg(s.Yaw):F0} pitch {Deg(s.Pitch):F0} distance {s.Distance:F1}, aim speed {m.AimSpeed.Length():F1}, cuts {Cuts}{vantage}");
        }
    }

    /// <summary>It starts afresh from the original's camera, as it's turned on.</summary>
    public void Begin()
    {
        _motion = null;
        _turnOf = null;
        _stateWas = null;
        _correction = null;
        _vantage = null;
        _vantageSide = 0;
        _counts = default;
        _followOf = null;
        _pan = null;
        TurnEnded();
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

    /// <summary>The turn ends: the director has the camera again, and forgets the target, the aim and the plan.</summary>
    internal void TurnEnded()
    {
        // The first tick after looks at once.
        _sinceDecide = int.MaxValue / 2;
        _rested = (null, Vector3.Zero);
        Released = false;
        _cone.Clear();
        _headingWas = null;
        _meWas = null;
        _framing = null;
        _spellAim = null;
        _aiming = null;
        _plan = null;
        _volley = null;
        _walk = null;
        _opened = false;
        _opening = null;
        _height = null;
        _ahead = null;
        _behind = null;
        _carried = 0;
        _swing = null;
        _swung = 0;
        _hiddenFor = 0;
        _lastTurn = 0;
        _framingTo = null;
        ForgetBlowAim();
        _shoulderDistance = null;
        _glided = false;
        _letGo = 0;
        _leadBy = null;
    }

    /// <summary>The live battle as this tick reads it, under Camera: Enhanced.</summary>
    private readonly CameraScene _live = new();

    /// <summary>The scene this tick reads.</summary>
    private CameraScene _scene = null!;

    /// <summary>
    /// A tick of Camera: Enhanced, after the original's camera has stepped: it reads the live battle (<see cref="CameraScene.Read"/>).
    /// </summary>
    /// <param name="original">The original's camera, which goes on underneath.</param>
    /// <param name="glide">The bodies the original's glide runs between, while one is on.</param>
    internal void Step(Battle battle, FollowCamera original, (Body From, Body To)? glide)
    {
        _live.Read(battle);
        Step(_live, new DrawnCamera(original.Position, original.Aim, original.LookXZ), glide is { } g
            ? (new ShotSubject(g.From.Sphere.Position, g.From.ScaledRadius), g.To != g.From ? new ShotSubject(g.To.Sphere.Position, g.To.ScaledRadius) : null)
            : null);
    }

    /// <summary>
    /// What else each shot must hold this tick, beyond what it finds for itself: Start Early's director's beats of other actions
    /// (<see cref="BattleDirector"/>). None under Camera: Enhanced.
    /// </summary>
    public Func<Shot, IReadOnlyList<ShotSubject>, Shot>? Reframe { get; set; }

    /// <summary>A tick, reading <paramref name="scene"/>: the live battle's, or the drawing's.</summary>
    /// <param name="original">The original's camera, which goes on underneath.</param>
    /// <param name="glide">Where the bodies the original's glide runs between are, while one is on.</param>
    public void Step(CameraScene scene, DrawnCamera original, (ShotSubject From, ShotSubject? To)? glide)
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
        PlaceVantage();
        // The point the shot follows whoever's turn it is by, drawn after their body, or put on it where it was put somewhere.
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
        // That tick spent in the director's hold, the cut is owed: taken as the hold ends, if the character still stands as they did.
        // Dropped, a turn that opened on a hold's last tick was glided to instead, a half-turn round in a second (the user's, Nov 11).
        if (scene.State != CombatState.Turn || fresh && !Holding)
        {
            _enterOwed = null;
        }
        else if (scene.Current is { } opener)
        {
            var stands = (scene.Centre(opener), scene.Heading(opener));
            if (entering && Holding)
                _enterOwed = stands;
            else if (_enterOwed is { } owed && (Vector3.Distance(owed.At, stands.Item1) > 0.05f || Vector2.Dot(owed.Heading, stands.Item2) < MathF.Cos(Rad(2))))
                _enterOwed = null;
            else if (_enterOwed is not null && !Holding)
                (entering, _enterOwed) = (true, null);
        }
        // An opening owed through the director's hold is entering as it's taken, so the director's draw-back lets it go too (the bandits' 1766).
        Entering = entering;
        // Aiming takes the camera back from the player's hand.
        if (scene.State is CombatState.TargetAttack or CombatState.TargetSpell or CombatState.TargetThrown or CombatState.PlaceArea)
            Released = false;

        var aimed = _aiming;
        _aiming = null;
        _cutNow = false;
        _turnBy = 0;
        _tracking = false;
        _walkMoved = null;
        _subjectsNew = false;
        var intent = Intent;
        (intent.Behind, intent.Framing, intent.FramingTo, intent.EyeRail, intent.Along) = (null, null, null, null, null);
        if (intent.Swung is { } swung)
            intent.Swung = swung with { Ago = swung.Ago + 1 };
        intent.Rail.Clear();
        var kindWas = Kind;
        Opened = null;
        _heldMoving = false;
        var goal = Decide(originalShot, glide, aimed);
        // A turn opening where the shot shown, or the one it's headed for, already serves the turn's: no cut and no new angle; the framing
        // over the shoulder is taken from it as it is, and the turn's own rules take it from there as the character walks.
        // So too as the director's hold lets go: the shot it held, where it serves what comes next, stays.
        var served = false;
        // A turn of the player's come back to on the shot shown, kept (EnterKeep): the last of the way is eased, never cut.
        var keptTurn = false;
        // Under the planner, a turn's first opening is cut or kept by the opener alone (Opener).
        var openerDecides = false;
        var letGo = _wasHolding && !Holding;
        _wasHolding = Holding;
        if (fresh)
            _openFresh = true;
        // A turn of the player's opening: the character's own shot, found afresh and cut to (the user's 16272, Nov 23: Alaron's turn opened
        // on a watching stop from across the field, kept because it served, and widened to 13). The shot shown is kept only as a turn is
        // come back to from a menu or an aim and it's already that shot near enough; between, it's glided to (EnterCutTurn).
        if (entering && scene.State == CombatState.Turn && !Released && _aiming is null && _motion is { } shownAt && _subjects.Count > 0)
        {
            var headed = Headed(shownAt);
            var opening = _openFresh;
            if (!Holding)
                _openFresh = false;
            // Under the planner, a turn's first opening cuts to the scorer's opening shot (CameraOpening), chosen from the view shown.
            // Its turn shot (TurnShot) is already that pose; the cut is the opener's alone: none where it kept the pose shown.
            if (opening && !Holding && Opener is { } opener && scene.Current is { } opensFor && opener(opensFor, headed, shownAt.Current) is { } chosen)
            {
                goal = chosen.Pose;
                (_cutNow, openerDecides) = (!chosen.Keep, true);
                // Held from here till the character first moves or turns (TurnShot). A battle's first turn had its opening taken in the
                // intro, and the shot the character stood in there (_stood) was held after the cut: B's own, 3 units off them and 5.9
                // back, glided to with nobody moving (tape 181521's 268, 173347's 276). The standing shot is taken afresh from the pose.
                (_opened, _opening) = (true, (scene.Centre(opensFor), scene.Heading(opensFor)));
                _stood = (0, scene.Centre(opensFor), null);
                if (chosen.Keep)
                    (served, keptTurn) = (true, true);
            }
            var freshShot = goal;
            // Under the planner a turn come back to while its opening holds stays on the opening's pose (section 16).
            if (!opening && !(Opener is not null && _opening is not null) && MathF.Abs(Shot.Wrap(goal.Yaw - headed.Yaw)) <= Rad(t.EnterKeepTurn)
                && Vector3.Distance(goal.Aim, headed.Aim) <= t.EnterKeepAim
                && MathF.Max(goal.Distance, headed.Distance) <= MathF.Min(goal.Distance, headed.Distance) * t.EnterKeepZoom)
            {
                (served, keptTurn) = (true, true);
                goal = KeepTurn(goal, headed);
            }
            if (!Holding)
                Opened = new TurnOpening(freshShot, headed, kindWas, opening, served);
        }
        else if ((entering || letGo) && !Released && _aiming is null && _motion is { } before && _subjects.Count > 0)
        {
            var headed = Headed(before);
            // As the hold lets go of a camera still turning hard toward the shot it held, an AI's plan the other way round would send it
            // back the way it came: the shot it's headed for is kept as the plan instead, while the player only watches.
            var back = letGo && Watched && scene.State != CombatState.Turn && MathF.Abs(before.Speeds.Yaw) > Rad(20)
                && Shot.Wrap(goal.Yaw - headed.Yaw) * before.Speeds.Yaw < 0 && MathF.Abs(Shot.Wrap(goal.Yaw - headed.Yaw)) > Rad(8);
            if (back || _finder.Serves(headed, _subjects, goal.Distance))
            {
                served = true;
                if (scene.State == CombatState.Turn)
                {
                    goal = KeepTurn(goal, headed);
                }
                else if (_plan is { } kept && _walk is null && _volley is null)
                {
                    _plan = (kept.Who, headed);
                    goal = headed;
                }
            }
        }
        // Start Early's director: widened, or another taken, to hold what else is happening.
        Steady = false;
        HeldOff = false;
        var own = goal;
        // Not the opener's pose: the scorer chose it whole, the character's sight a refusal, and reframed it hid them (rats 7885, Alaron
        // cut to yaw 96° pitch 10° from the 90° and 14° chosen, behind a rat).
        // Nor while the opener's pose is held, standing (Opening): reframed, it turned 18° with nobody moving (tape 180651's 7024).
        // Nor, under the planner, in a menu, which holds the pose shown (section 16).
        if (!Released && !_intro && !openerDecides && !(Opener is not null && (Opening || _heldMoving))
            && !(Opener is not null && scene.State is CombatState.MenuSpells or CombatState.MenuItems or CombatState.TroubadourPrompt or CombatState.Pause)
            && Reframe is { } reframe)
            goal = reframe(goal, _subjects);
        // What carries the shot (the walker, an AI's walk's rail) carries only a goal still aimed where this camera's own was: a goal
        // the director put elsewhere (a stop, the quiet's shot) doesn't move with them, and carried it ran the view past it (2.6 in the
        // bandits' split fight).
        var carries = Vector3.Distance(own.Aim, goal.Aim) <= 0.5f;
        if (Steady)
            _cutNow = false;
        // The player's own camera is the original's as it is; the director's shots keep their distance.
        if (!Released)
            goal = goal with { Pitch = Math.Clamp(goal.Pitch, Rad(-60), Rad(89)), Distance = MathF.Max(goal.Distance, t.NearestDistance) };
        Planned = goal;

        var caps = t.Caps;
        var player = scene.Current is { } who && !scene.Controlled(who) ? who : null;
        Walking = !Released && _aiming is null && scene.State == CombatState.Turn && player is not null;
        goal = Drift(goal, scene);
        Goal = goal;
        // Whether the character is out of the shot shown in their turn, which their turn's first tick cuts for.
        var edge = 0f;
        if (!Released && scene.State == CombatState.Turn && player is { } me && _motion is { } shown)
        {
            var (x, y, depth) = ShotFraming.OnScreen(shown.Current, scene.Centre(me), t.Lens);
            edge = depth <= 0 ? float.PositiveInfinity : MathF.Max(MathF.Abs(x), MathF.Abs(y));
        }
        var lost = edge > 1;
        Quick = Released || _aiming is not null;
        if (_motion is null)
        {
            // The battle's first shot is cut to: there's nothing yet to move from.
            _motion = new CappedMotion(goal, caps);
            Camera.Cut();
        }
        // The player walking, the goal glides and the camera rides it (below), so it neither trails them nor needs to catch up.
        _motion.Caps = _aiming is not null ? caps with { Aim = caps.Aim * t.AimingAcceleration, Settle = caps.Settle * MathF.Sqrt(t.AimingAcceleration) }
            : Walking ? new MotionCaps(caps.Aim * t.GlidePace, caps.Turn * t.GlidePace, caps.Zoom * t.GlidePace, caps.Settle * MathF.Sqrt(t.GlidePace),
                caps.TurnSettle * MathF.Sqrt(t.GlidePace), caps.ZoomSettle * MathF.Sqrt(t.GlidePace))
            : caps;
        // Start Early's director drawing back to hold what else is happening (a result, a walker): the view widens quicker than it
        // closes in, so what it widens for isn't left at the frame's edge while it does; and it brakes as quickly as it widened, so a goal
        // that comes back while it's still drawing back isn't coasted past (the user's zoom out and back in, Nov 20).
        // The brake no quicker than stops the widening this tick: past that it's a zoom in, at the ordinary cap, not set off at the
        // brake's (a pan with a walker taking over from B's goal of 31 zoomed in to 7.5 at three times the cap, the bandits' 10617).
        if (Reframe is not null && !Released && _aiming is null && goal.Distance > _motion.Current.Distance * 1.05f)
            _motion.Caps = _motion.Caps with { Zoom = _motion.Caps.Zoom * t.DrawBackPace, ZoomSettle = _motion.Caps.ZoomSettle * MathF.Sqrt(t.DrawBackPace) };
        else if (Reframe is not null && !Released && _aiming is null && _motion.Speeds.Distance > 0 && goal.Distance < _motion.Current.Distance)
            _motion.Caps = _motion.Caps with
            {
                Zoom = MathF.Max(_motion.Caps.Zoom, MathF.Min(_motion.Caps.Zoom * t.DrawBackPace, _motion.Speeds.Distance * 60)),
                ZoomSettle = _motion.Caps.ZoomSettle * MathF.Sqrt(t.DrawBackPace),
            };
        if (TravelCap is { } flight && !Walking && _aiming is null && flight > _motion.Caps.Aim)
            _motion.Caps = _motion.Caps with { Aim = flight, Settle = _motion.Caps.Settle * MathF.Sqrt(flight / MathF.Max(_motion.Caps.Aim, 1e-3f)) };
        // Taken up only once the view turns and pitches slower than the cap could stop in a moment, and kept while the stop lasts: taken
        // up while the view still climbed toward a turn's shot, the camera couldn't brake under it and went on up to 51° (the wolves'
        // split battle).
        if (TurnCap is null)
            _turnCapped = false;
        else
            _turnCapped = true;
        // The cap is on setting off, not on braking: where the view turns away from its goal, or couldn't stop in time under the cap,
        // the turn's own brakes it, so a goal that moves under a capped turn isn't gone past and come back from.
        if (_turnCapped && TurnCap is { } turning && !Walking && _aiming is null && turning < _motion.Caps.Turn
            && !Braking(_motion.Speeds.Yaw, Shot.Wrap(goal.Yaw - _motion.Current.Yaw), Rad(turning))
            && !Braking(_motion.Speeds.Pitch, goal.Pitch - _motion.Current.Pitch, Rad(turning)))
            _motion.Caps = _motion.Caps with { Turn = turning, TurnSettle = _motion.Caps.TurnSettle * MathF.Sqrt(turning / MathF.Max(_motion.Caps.Turn, 1e-3f)) };
        // And its turn cruises at TurnTop rather than whipping round: a stop 100° round went at 76°/s (the user's fight, 4370, Nov 23).
        _motion.TurnSpeedMost = _turnCapped && TurnTop is { } top && !Walking && _aiming is null ? Rad(top)
            // In the player's own turn under the director, a steady follow too: the trailing shot turned at 90°/s as a turn began.
            : Mode == ViewMode.Control && _aiming is null ? Rad(t.WalkTurnMost) : float.PositiveInfinity;
        // Under Start Early's director the pitch never moves faster than ControlPitchRate outside a cut, an aim's pan and the player's hand:
        // one height through the fight (a shoulder shot's glide rose 18° to 21° at 78°/s, the bandits' fight).
        _motion.PitchSpeedMost = Mode is ViewMode.Watch or ViewMode.Control && _aiming is null ? Rad(t.ControlPitchRate) : float.PositiveInfinity;
        _motion.GoalJump = t.GoalJump;
        // The director's shots are trailed, so a goal that stops isn't overshot; the player's hand is the original's shot itself (below).
        _motion.MostFollowed = (0, 0);
        _motion.NearestDistance = MathF.Min(t.NearestDistance, goal.Distance);
        // Under Start Early's director what the shot's carried by (the walker, the turn with them, an AI's walk's shot) eases in and out,
        // so the view neither kicks as a body sets off nor stops dead as it stops (the user's 3757 and 4826, Nov 23).
        _motion.CarryEased = Mode is ViewMode.Watch or ViewMode.Control;
        // In the player's turn, and in an action whose body walks, the shot moves with the walker, as a third person's camera does: only
        // the change of framing is capped, so the view never trails one who runs, and stops as they stop. It's carried by the point that
        // follows them, so their stride doesn't jolt it.
        var (carriedBy, turnedBy) = (Vector3.Zero, 0f);
        if ((Walking || _tracking) && !_standHeld && _followOf is { } walker && walker == _scene.Current && carries)
        {
            (carriedBy, turnedBy) = (_follow.Moved, _turnBy);
            // Gliding, the turn carried is smoothed: its speed follows the orbit's and the easing's as a critically damped spring
            // (TurnSmoothing), so the view starts and stops turning without a kick, and what it falls short by the glide makes up.
            if (Walking)
            {
                if (!_glided)
                    (_turnRate, _turnRateSpeed) = (0, 0);
                Smooth(ref _turnRate, ref _turnRateSpeed, _turnBy, 1 / MathF.Max(t.TurnSmoothing, 1e-3f));
                turnedBy = _turnRate;
            }
            _motion.Carry(carriedBy);
            // And turned with the way to its target as they walk round it, so the angle doesn't trail them either.
            if (turnedBy != 0)
                _motion.Turn(turnedBy);
        }
        // An AI's walk: carried along with its shot's own change, so the eye that moves a little and the turn after the walker don't trail.
        if (_walkMoved is { } moved && carries)
            _motion.Follow(moved.From, moved.To);

        // The view's turn evened over about half a second: the way it has been turning.
        _recentTurn += (_motion.Speeds.Yaw - _recentTurn) / 30;
        var now = _motion.Current;
        var travel = Vector3.Distance(goal.Aim, now.Aim);
        // A swing round is judged only where the yaw means something: not looking straight down.
        var turn = MathF.Max(now.Pitch, goal.Pitch) < Rad(75) ? MathF.Abs(Shot.Wrap(goal.Yaw - now.Yaw)) : 0;
        var tilt = MathF.Abs(goal.Pitch - now.Pitch);
        // Never while the player walks the character: the stick's way would turn under them. Their turn begins with them in view, cut
        // to unless it's near.
        var mayCut = !Released && (!Walking || entering);
        // While the player watches, a shot of the director's own (Steady) is flown to rather than cut to within WatchCutDistance: a hard
        // cut says a party member's turn is the player's.
        var cutDistance = Watched && Steady ? t.WatchCutDistance : t.CutDistance;
        var cut = !Holding && !_intro && (_cutNow || !openerDecides && (mayCut && (travel > cutDistance || turn > Rad(t.CutTurn) || tilt > Rad(t.CutPitch))
            // A turn come back to on the shot shown kept eases the last of the way even with the character a little past the frame's
            // edge: the kept shot holds them, and a cut of an unturned view by a unit or so of aim is a notch while the player holds the
            // stick (the bandits' 2646 before the walked turn's low shot: edge 1.01, 1.4 of aim, 0° round).
            || entering && !Released && !keptTurn && (lost || !served && (travel > t.EnterCutDistance || turn > Rad(t.EnterCutTurn)))
            // Under Start Early, a turn opening on a shot back the other way from a camera still drifting is cut to rather than turned
            // back to: the watch's drift had carried the view 31° one way and the turn's shot took it 26° back (the bandits, Nov 22).
            // The way it drifted is the way the view has turned over the last half second (_recentTurn), not this tick's alone: a new
            // plan a few degrees back just before the turn opened had already turned the view round toward it, and the turn's shot 16°
            // back was glided to (the bandits' 12951–12955).
            || entering && Mode is ViewMode.Watch or ViewMode.Control && turn > Rad(8) && Shot.Wrap(goal.Yaw - now.Yaw) * _recentTurn < 0
                && MathF.Abs(_recentTurn) > Rad(1)));
        if (Holding)
            _cutNow = false;
        // Into an aim, about one, or back from one to the turn, the move is a pan, not a cut, so the player sees where they're aiming. A
        // pan carries on through its state, its end following the goal; a new state is judged afresh.
        var (aimingNow, wasAiming) = (_aiming is not null, aimed is not null);
        if (Released || _cutNow || _pan is { } p && p.State != _scene.State)
            _pan = null;
        if (_pan is null && !Released && !_cutNow && !Holding
            && (aimingNow && (wasAiming ? cut : travel > 1 || turn > Rad(10) || tilt > Rad(10)) || wasAiming && entering && cut))
        {
            // Long enough for its travel, and for its turn and tilt to peak no faster than PanTurnMost: smootherstep peaks at 1.875
            // times its mean (a fresh shot over the shoulder 175° round took 20 ticks, 980°/s: the user's 4769, Nov 28).
            var byTravel = Math.Clamp((int)MathF.Round(t.PanTicks + travel * t.PanTicksPerUnit), t.PanTicks, Math.Max(t.PanTicks, t.PanMostTicks));
            var byTurn = (int)MathF.Ceiling(1.875f * 60 * MathF.Max(turn, tilt) * 180 / MathF.PI / MathF.Max(t.PanTurnMost, 1));
            var (yawSpeed, pitchSpeed, zoomSpeed) = _motion.Speeds;
            _pan = (_scene.State, now, 0, Math.Max(byTravel, byTurn), (_motion.AimSpeed, yawSpeed, pitchSpeed, zoomSpeed));
        }
        Quick |= _pan is not null;
        if (_pan is { } pan)
        {
            var done = pan.Done + 1;
            var s = (float)done / pan.Ticks;
            // Eased in and out to its acceleration (smootherstep), setting off at the speed the camera had (the quintic's start tangent,
            // gone by its end), and moved with the speed it gives, so a pan neither drops the speed it began with (4975: a walk's carry, 3.6
            // units a second to none) nor, where it ends or gives way, the speed it has (6634: the eye at 61 units a second to none).
            var panned = Blend(pan.From, goal, s * s * s * (s * (6 * s - 15) + 10));
            var lead = s * (1 + s * s * (-6 + s * (8 - 3 * s))) * pan.Ticks / 60f;
            var v0 = pan.Speed;
            _motion.PanTo(new Shot(panned.Aim + v0.Aim * lead, Shot.Wrap(panned.Yaw + v0.Yaw * lead), panned.Pitch + v0.Pitch * lead,
                panned.Distance * MathF.Exp(v0.Distance * lead)));
            _pan = done >= pan.Ticks ? null : pan with { Done = done };
        }
        else if (_intro)
        {
            // The intro's push in is placed along the turn's line, not chased (Intro).
            _motion.Cut(goal);
        }
        else if (cut)
        {
            _motion.Cut(goal);
            Camera.Cut();
            Cuts++;
        }
        else if (Released)
        {
            // The player's hand on the camera: the original's shot as it is, which eases itself (its leash and its orbit's turn). Chasing
            // it again under caps carried the view past where the player stopped turning, and it swung back.
            _motion.Cut(goal);
        }
        else if (Walking && !_standHeld)
        {
            // The player's turn: its goal glides after the shot found (ShotGlide), its place, speed and acceleration all continuous, so a
            // new framing, target or distance bends the view's course rather than kicking it; and the camera rides the glide at its speed,
            // carried with the character and the orbit as the glide is, so it neither trails nor needs to catch up.
            _glide.Time = t.GlideTime;
            if (_glided)
            {
                _glide.Carry(carriedBy);
                _glide.Turn(turnedBy);
            }
            else
            {
                // From a camera still moving (an action's shot it was on its way to): each of its channels carries on only where the
                // shot found is far enough on for the glide to land on it; else the camera slows to its rest and the glide goes on from there.
                var (yawSpeed, pitchSpeed, zoomSpeed) = _motion.Speeds;
                _glide.Reset(_motion.Current, (_motion.AimSpeed, yawSpeed, pitchSpeed, zoomSpeed), _motion.Rest, goal);
            }
            _glide.Step(goal);
            // Ridden no faster than stops where the glide lands: a glide across the field slows harder than the caps do. Where it lands,
            // not the shot found, which a glide following a shot that moves goes a little past as it slows.
            _motion.Step(_glide.Current, _glide.Speeds, _glide.Landing);
        }
        else
        {
            // A long way to go may be a swoop (TravelZoom): stood back by the way left, both ends in view, coming down as it arrives.
            _motion.Step(t.TravelZoom > 0 && travel * t.TravelZoom > goal.Distance ? goal with { Distance = travel * t.TravelZoom } : goal);
        }
        HitCut = cut && _pan is null && Kind.StartsWith("the hit", StringComparison.Ordinal);
        _glided = Walking && !_standHeld && _pan is null && !cut;
        if (cut && Walking)
        {
            _glide.Time = t.GlideTime;
            _glide.Reset(goal, default);
            _glided = true;
        }
        var shot = _motion.Current;
        Place(shot);

        // A shot kept from an earlier tick (a volley's, a choice held) keeps what it was found for.
        if (_subjectsNew || Kind != intent.Kind)
            intent.Subjects.Clear();
        if (_subjectsNew)
            intent.Subjects.AddRange(_subjects);
        (intent.Goal, intent.Shown, intent.Kind, intent.Lens) = (goal, shot, Kind, t.Lens);
        (intent.Turn, intent.Target, intent.Follow) = (_scene.Current, _scene.State == CombatState.Turn ? _behind?.Target ?? Target : Target, FollowAt);
        (intent.Vantage, intent.Field) = (_vantage, _finder.Field);
    }

    /// <summary>
    /// A new shot of <paramref name="subjects"/> that keeps the shot shown: that shot itself, where it serves them; else it widened (or
    /// raised to a planned pitch) the same way round, aimed at their middle, where that serves. Null where neither does, and a new angle
    /// has to be found. The vantage's side is a preference among new angles, never a reason to leave a shot that serves.
    /// </summary>
    private Shot? Kept(IReadOnlyList<ShotSubject> subjects)
    {
        if (_motion is not { } m || _finder is not { } finder)
            return null;
        var headed = Headed(m);
        if (finder.Serves(headed, subjects))
            return headed;
        var t = Tuning;
        var pitch = Math.Clamp(headed.Pitch, Rad(t.PlannedPitches.Min()), Rad(t.PlannedPitches.Max()));
        foreach (var p in (float[])[pitch, Rad(t.PlannedPitch), Rad(t.PlannedPitches.Max())])
        {
            var widened = finder.Framed(subjects, headed.Yaw, p);
            if (finder.Serves(widened, subjects) && finder.HiddenWeight(widened, subjects) == 0)
                return widened;
        }
        return null;
    }

    /// <summary>
    /// The watch's drift (docs/systems/cameras.md, "The watch"): while the player only watches, <paramref name="planned"/> turned about its
    /// aim by how far the drift has carried it since that shot was planned, the drift's rate easing toward <see cref="CameraTuning.WatchTurn"/>
    /// under <see cref="CameraTuning.WatchEase"/>. The camera follows the turned goal under its own caps, so the drift starts, stops and
    /// hands back to a shot of the player's turn without a kick. Looking <see cref="CameraTuning.WatchAhead"/> on, where the drift would
    /// lose what the shot must hold, it turns round, or, turned round lately, eases to rest. Under the player's control (their turn open,
    /// their hand on the camera, an aim) it's off at once: the shot the turn keeps or cuts to is planned from the camera as it is.
    /// </summary>
    private bool _driftBack, _drawingOut;

    /// <summary>The view's yaw speed evened over about half a second, radians a second (the turn-opening cut against a drift).</summary>
    private float _recentTurn;

    private Shot Drift(Shot planned, CameraScene scene)
    {
        var t = Tuning;
        // Without the director (Camera: Enhanced, Original turns) there's no watch yet: tried, the drift there framed a tenth of the
        // actions' pairs against the vantage's side and roughened the over-the-shoulder glide that follows (EnhancedCameraBattleTests).
        // A turn of the player's drawn while it waits to open (TurnPending) is still watched: nobody has the stick yet, so it drifts.
        var watch = Mode == ViewMode.Watch && _aiming is null && _pan is null && !_intro && (!Walking && scene.State != CombatState.Turn || TurnPending)
            // Under the planner a menu holds the pose shown (docs/battle-camera-design.md, section 16).
            && !(Opener is not null && scene.State is CombatState.MenuSpells or CombatState.MenuItems or CombatState.TroubadourPrompt or CombatState.Pause);
        Watching = watch;
        _driftTicks++;
        if (!watch || _motion is null)
        {
            // A drift drawn out eases back in rather than letting go at once, which would close the view in with a kick.
            var outBy = _driftPush < 0 && _motion is not null ? MathF.Min(0, _driftPush + t.WatchPush / 60) : 0;
            (_driftRate, _driftAngle, _driftPlanned, _driftGoal, _driftPush, _movePush, MoveShown) = (0, 0, null, null, outBy, 0, null);
            return outBy < 0 ? planned with { Distance = planned.Distance * (1 - outBy) } : planned;
        }
        var move = Move;
        // The drift isn't the shot's (docs/systems/cameras.md, "The watch"): on a shot kept it runs on as it was; on a shot newly adopted
        // (nearer the last drifted goal than the last planned, or far from both) it's re-based, its angle, rate, sign and push carried
        // over onto the new shot, which it turns about, so the view never stops or turns back because who asks for the shot changed. Only
        // as the watch begins does it start, from rest.
        var starting = _driftPlanned is null;
        var fresh = true;
        if (_driftPlanned is { } was && _driftGoal is { } drifted)
        {
            var fromPlanned = MathF.Abs(Shot.Wrap(planned.Yaw - was.Yaw)) + Vector3.Distance(planned.Aim, was.Aim) * 0.05f;
            var fromDrifted = MathF.Abs(Shot.Wrap(planned.Yaw - drifted.Yaw)) + Vector3.Distance(planned.Aim, drifted.Aim) * 0.05f;
            fresh = fromPlanned > 0.1f || fromPlanned > fromDrifted;
        }
        _driftPlanned = planned;
        // A new move takes over from the push the last one had (its push in easing out below unless it pushes too), never from none.
        if (fresh)
            _pushSpent = false;
        // The move's turn: an orbit at its own rate, a pan's and a push's slower, a spent push handing over to an orbit.
        var pushing = move is { Kind: WatchMoveKind.Push } && !_pushSpent;
        var turn = Rad(move switch
        {
            { Kind: WatchMoveKind.Orbit } o => o.Rate,
            { Kind: WatchMoveKind.Pan } p => p.Rate,
            { Kind: WatchMoveKind.Push } => pushing ? t.WatchPushTurn : t.WatchTurn,
            _ => t.WatchTurn,
        });
        if (fresh)
        {
            // Looked at again on the new shot: blocked on the last isn't blocked on this one.
            _driftBlocked = false;
            // Starting, the way the camera is about to turn to the shot, so the drift carries the move on rather than fighting it; else
            // the way it already turns; else the way the director's move says: against either, the drift and the camera's own turn
            // cancelled and the camera stood still (the wolves' fight, B's shots between stops).
            if (starting)
            {
                var toward = Shot.Wrap(planned.Yaw - _motion.Current.Yaw);
                if (MathF.Abs(toward) > Rad(5))
                    _driftSign = MathF.Sign(toward);
                else if (MathF.Abs(_motion.Speeds.Yaw) > Rad(1))
                    _driftSign = MathF.Sign(_motion.Speeds.Yaw);
                else if (move is { Sign: not 0 } m)
                    _driftSign = m.Sign;
            }
            // Re-based, the angle is kept within its farthest about the new shot; where the shot it then makes doesn't hold what it must,
            // the drift turns back toward the shot planned (_driftBack), as it does for a subject that steps away.
            else
            {
                _driftAngle = Math.Clamp(_driftAngle, -Rad(t.WatchMost), Rad(t.WatchMost));
            }
        }
        // An AI's walk shown on its rail is a moving shot already: the drift waits for it to stop.
        // Only while the rail moves: once the walk's shot comes to rest, a still camera there would read as the player's (rats, Nov 22).
        // Not on a goal held off for a stop to come (HeldOff), which stands while a walk it doesn't show moves: waiting on that rail held
        // the drift at rest (tape 093806, from 8646). The quiet's shot waits on it still (8620 to 8646 there): let go there too, the
        // fights' walk distance reversed 8 to 11 and the walkers' bound broke.
        var railing = _walkMoved is { } rail && !Stopped && !HeldOff && (Vector3.Distance(rail.From.Aim, rail.To.Aim) * 60 > 0.3f
            || MathF.Abs(Shot.Wrap(rail.To.Yaw - rail.From.Yaw)) * 60 > Rad(2));
        // Blocked, and its push in spent: it turns back the other way where that's clear rather than rest, the push easing back out as it
        // goes. By then it has stood two seconds and more, so this isn't the view going past a shot and coming back.
        if (_driftBlocked && (_driftPush >= t.WatchPushMost || _driftPush <= -t.WatchPushOut) && _driftTicks - _driftLooked >= Math.Max(1, t.WatchLook))
        {
            _driftLooked = _driftTicks;
            if (DriftClear(Ahead(-_driftSign)))
                (_driftSign, _driftBlocked) = (-_driftSign, false);
        }
        // Carried along a rail, the drift that follows goes on the way the rail turned it, not back (the bandits' fight, 3027: 65° round and
        // 8° back as a walk's rail came to rest).
        if (railing && MathF.Abs(_motion.Speeds.Yaw) > Rad(1))
            _driftSign = MathF.Sign(_motion.Speeds.Yaw);
        var want = railing || _driftBlocked ? 0 : _driftSign * turn;
        // Near its farthest, it eases to rest there: v²/2a short of it, slowing as fast as WatchEase lets it.
        var left = Rad(t.WatchMost) - _driftSign * _driftAngle;
        if (want != 0 && _driftRate * _driftSign > 0 && left <= _driftRate * _driftRate / (2 * Rad(t.WatchEase)) + MathF.Abs(_driftRate) / 60)
            want = 0;
        if (want != 0 && (fresh || _driftTicks - _driftLooked >= Math.Max(1, t.WatchLook)))
        {
            _driftLooked = _driftTicks;
            if (!DriftClear(Ahead(_driftSign)))
            {
                // Blocked the way it goes: on a shot just planned it may turn the other way; drifting already, it eases to rest rather
                // than coming back the way it came, till the next shot is planned.
                // Only on a shot just planned: drifting already, turning the other way turned the camera back on the way it came in
                // (the bandits' fight, 6193: 57° round to a stop and 8° back).
                if (fresh && DriftClear(Ahead(-_driftSign)))
                    _driftSign = -_driftSign;
                else
                    _driftBlocked = true;
                want = _driftBlocked ? 0 : _driftSign * turn;
            }
        }
        // Where what it must hold has since left the goal the drift and the move make of the shot planned (a stop's subject stepping
        // toward the frame's edge after the drift had come to rest there, or the move's push in had closed on it), and the shot planned
        // still holds it: the drift turns back toward the shot planned and the push eases out, till the goal holds them again, rather than
        // resting off them through the strike and its hold (the bandits' split fight, 5767: a Miss on Alaron held at the frame's edge).
        _driftBack = (_driftBlocked || _pushSpent) && (MathF.Abs(_driftAngle) > Rad(0.5f) || _movePush > 0 || _driftPush > 0)
            && !DriftClear(planned with { Yaw = Shot.Wrap(planned.Yaw + _driftAngle), Distance = planned.Distance * (1 - _driftPush) * (1 - _movePush) })
            && DriftClear(planned);
        if (_driftBack)
        {
            want = MathF.Abs(_driftAngle) > Rad(0.5f) ? -MathF.Sign(_driftAngle) * turn : 0;
            _movePush = MathF.Max(0, _movePush - t.WatchPushRate / 60);
            _driftPush = MathF.Min(_driftPush, MathF.Max(0, _driftPush - t.WatchPush / 60));
            _pushSpent = true;
        }
        var ease = Rad(t.WatchEase) / 60;
        _driftRate += Math.Clamp(want - _driftRate, -ease, ease);
        _driftAngle += _driftRate / 60;
        var goal = planned with { Yaw = Shot.Wrap(planned.Yaw + _driftAngle) };
        // Blocked both ways round, it pushes in slowly instead, by proportion, so the camera still moves (WatchPush): a blocked drift at
        // rest on a stop read as the player's turn (the wolves, Nov 22).
        // Never so far in that what it must hold leaves the frame, as the move's push in isn't: blocked both ways round on a result's
        // stop holding four bodies across 15 units, it pushed in 12% and its target left the frame's edge (the bandits with their boss,
        // Nov 24, Rheda struck at 1704).
        // Refused from rest, it draws out by as much instead (a negative push), so the camera still moves, and once out goes on out; let
        // go, either eases back to none.
        var step = t.WatchPush / 60;
        float push;
        if (_driftBlocked && MathF.Abs(_driftRate) < Rad(1))
        {
            // Refused part way in, it draws out from there rather than resting (the wolves' fight: 2 s still, blocked, 5% in): once
            // drawing out it goes on out, to WatchPushOut, where it looks the other way round again.
            if (_driftPush < 0 || _drawingOut)
                push = -step;
            else if (DriftClear(goal with { Distance = goal.Distance * (1 - MathF.Min(t.WatchPushMost, _driftPush + step)) * (1 - _movePush) }))
                push = step;
            else
                (push, _drawingOut) = (-step, true);
        }
        else
        {
            push = -Math.Clamp(_driftPush, -step, step);
            _drawingOut = false;
        }
        _driftPush = Math.Clamp(_driftPush + push, -t.WatchPushOut, t.WatchPushMost);
        // A push in: a share of the distance a second, to WatchPushDeep, never so far in that the stop's bodies leave the frame; spent or
        // blocked, it hands over to an orbit at WatchTurn, so the camera still moves.
        if (pushing)
        {
            var deeper = MathF.Min(t.WatchPushDeep, _movePush + move!.Value.Rate / 60);
            // On its own look, not the drift's: sharing the drift's, which looks every WatchLook ticks first, the push never looked and
            // closed in to WatchPushDeep whatever it lost (the bandits' split fight, 5767: a Miss on Alaron pushed out to the frame's edge).
            if (_driftTicks - _pushLooked >= Math.Max(1, t.WatchLook) || deeper >= t.WatchPushDeep)
            {
                _pushLooked = _driftTicks;
                var ahead = goal with { Distance = goal.Distance * (1 - _driftPush) * (1 - MathF.Min(t.WatchPushDeep, deeper + move.Value.Rate * t.WatchAhead)) };
                if (deeper >= t.WatchPushDeep || !DriftClear(ahead))
                    _pushSpent = true;
            }
            if (!_pushSpent)
                _movePush = deeper;
        }
        else if (_movePush > 0 && !_driftBack)
        {
            // A push in the last move made, eased out under the move that took over.
            _movePush = MathF.Max(0, _movePush - t.WatchPushRate / 60);
        }
        goal = goal with { Distance = goal.Distance * (1 - _driftPush) * (1 - _movePush) };
        MoveShown = move is { Kind: WatchMoveKind.Push } && _pushSpent ? new WatchMove(WatchMoveKind.Orbit, _driftSign, t.WatchTurn)
            : move is { } chosen ? chosen with { Sign = _driftSign } : new WatchMove(WatchMoveKind.Orbit, _driftSign, t.WatchTurn);
        _driftGoal = goal;
        return goal;

        Shot Ahead(int sign) => planned with { Yaw = Shot.Wrap(planned.Yaw + _driftAngle + sign * turn * t.WatchAhead) };
    }

    /// <summary>Whether a shot the drift would turn to still holds what it must, seen.</summary>
    private bool DriftClear(Shot shot)
    {
        if (_finder is { } field && field.Outside(shot.Eye))
            return false;
        // Never across the vantage's line for the pair it features, where it was on the vantage's side.
        if (_vantage is { } vantage && _scene.Current is { } who && Target is { } other && other != who && _driftGoal is { } now
            && Vantage.Side(_scene.Centre(who), _scene.Centre(other), vantage) is { } side
            && ShotFinder.Across(now, side, Tuning.Lens) >= 0 && ShotFinder.Across(shot, side, Tuning.Lens) < 0)
            return false;
        if (DriftSees is { } sees)
            return sees(shot);
        if (_finder is not { } finder || _subjects.Count == 0)
            return true;
        // Framed, and seen but for what weighs nothing.
        return ShotJudge.Serves(shot, _subjects, new SightQuestion { Lens = Tuning.Lens, Sight = finder.Sight, SeenAbove = 0 });
    }

    /// <summary>The shot a camera is headed for: where it comes to rest if it's still moving, else where it is.</summary>
    private static Shot Headed(CappedMotion m) => m.Moving ? m.Rest : m.Current;

    /// <summary>
    /// The turn's shot kept as <paramref name="headed"/> has it, which serves it: its framing over the shoulder taken from its angle, or
    /// with no enemy ahead its leash's, and its distance kept, so the turn opens on the shot shown.
    /// </summary>
    private Shot KeepTurn(Shot goal, Shot headed)
    {
        var t = Tuning;
        var pitch = Math.Clamp(headed.Pitch, Rad(t.Pitches.Min()), Rad(t.Pitches.Max()));
        if (_behind is { } b && _framing is not null)
        {
            _framing = (Shot.Wrap(headed.Yaw - b.Behind), pitch);
            (_framingTo, _swing, _swung) = (null, null, 0);
            var framed = FramedNow(b.Behind);
            _shoulderDistance = MathF.Max(framed.Distance, MathF.Min(headed.Distance, t.ShoulderDistance));
            Kind += ", the shot shown kept";
            return framed with { Distance = _shoulderDistance.Value };
        }
        if (_ahead is not null)
        {
            _ahead = (headed.Yaw, pitch, headed.Distance);
            Kind += ", the shot shown kept";
            return goal with { Yaw = headed.Yaw, Pitch = pitch, Distance = MathF.Max(goal.Distance, MathF.Min(headed.Distance, t.ShoulderDistance)) };
        }
        return goal;
    }

    /// <summary>The ground last found under the eye shown, and where.</summary>
    private (Vector2 At, float Y)? _ground;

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

    /// <summary>
    /// Under the planner the battle's first shot is the planner's, from its first drawn tick (docs/battle-camera-design.md, sections 10
    /// and 11): the mover is made on <paramref name="first"/> and cut to, as this camera's own first shot is, with the arena's sight for
    /// placing the eye over the ground. Nothing where the mover is already made.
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
    /// The chain's driver (<see cref="CameraDriver"/>) has the picture this tick, having stepped <see cref="Motion"/> toward
    /// <paramref name="goal"/>: the shot is placed as every other is, a cut counted, and the intent filled from the driver's take.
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
        (Goal, Planned, Watching, MoveShown, HitCut) = (goal, goal, true, null, false);
        Kind = driver.Line;
        Place(m.Current);
        var intent = Intent;
        intent.Subjects.Clear();
        intent.Subjects.AddRange(driver.Subjects);
        (intent.Goal, intent.Shown, intent.Kind, intent.Lens) = (goal, m.Current, Kind, Tuning.Lens);
        (intent.Behind, intent.Framing, intent.FramingTo, intent.EyeRail, intent.Along, intent.Move) = (null, null, null, null, null, driver.Line);
        intent.Rail.Clear();
        intent.Moved = (driver.Line, 0);
        // The handover's state kept current, so the turn that opens next judges its cut from the driven camera, not from the pose and
        // the turn it had before the sequence: the view's turn evened over half a second (the drift-reversal cut reads it), and no turn
        // of the player's open while the driver has the picture (so the next is a fresh one, its opening judged and TurnEnded run).
        _recentTurn += (m.Speeds.Yaw - _recentTurn) / 30;
        (_turnOf, _stateWas) = (null, null);
    }

    /// <summary>
    /// The aim's camera (<see cref="BattleAim"/>) has the picture this tick, the mover on <paramref name="shown"/>: placed as every other
    /// shot is and the intent filled. None of this camera's own state is stepped, so the turn it opened goes on when the aim gives the
    /// picture back. Aiming takes the camera from the player's hand, as here.
    /// </summary>
    internal void Aimed(Shot shown, string line, IEnumerable<ShotSubject> subjects)
    {
        if (_motion is not { } m)
            return;
        Released = false;
        (Goal, Planned, MoveShown, HitCut) = (shown, shown, null, false);
        Kind = line;
        Place(m.Current);
        var intent = Intent;
        intent.Subjects.Clear();
        intent.Subjects.AddRange(subjects);
        (intent.Goal, intent.Shown, intent.Kind, intent.Lens) = (shown, m.Current, Kind, Tuning.Lens);
        (intent.Behind, intent.Framing, intent.FramingTo, intent.EyeRail, intent.Along, intent.Move) = (null, null, null, null, null, line);
        intent.Rail.Clear();
        intent.Moved = (line, 0);
        _recentTurn += (m.Speeds.Yaw - _recentTurn) / 30;
    }

    /// <summary>
    /// Cuts to <paramref name="shot"/> now, from outside its own choosing: Start Early's director keeping a beat about to strike in shot
    /// (<see cref="BattleDirector"/>). Its own shot moves on from there.
    /// </summary>
    public void CutTo(Shot shot)
    {
        if (_motion is null || _finder is null)
            return;
        _motion.Cut(shot);
        _pan = null;
        _glided = false;
        Camera.Cut();
        Cuts++;
        Place(shot);
        Intent.Shown = shot;
    }

    /// <summary>A tick of a critically damped spring drawing <paramref name="x"/> after <paramref name="goal"/>, <paramref name="w"/> a second.</summary>
    private static void Smooth(ref float x, ref float v, float goal, float w)
    {
        const float tick = 1f / 60;
        var e = x - goal;
        var decay = MathF.Exp(-w * tick);
        var temp = (v + w * e) * tick;
        (x, v) = (goal + (e + temp) * decay, (v - w * temp) * decay);
    }

    /// <summary>Starts this tick's subjects afresh.</summary>
    private void NewSubjects()
    {
        _subjects.Clear();
        _subjectsNew = true;
    }

    private Shot Decide(Shot originalShot, (ShotSubject From, ShotSubject? To)? glide, (CombatState, Combatant, float)? aimed)
    {
        // Nothing left to act (the last enemy fallen, or the battle over): the shot shown is held, the results still shown as they land.
        // A lull with one side's field empty and reserves still to come isn't that for a turn of the player's: it's the character's, as
        // any turn with no enemy near is.
        if (_motion is { } over && !Released && (_scene.Current is null || !Fighting() && !PlayersLull(_scene.Current)))
        {
            Kind = _scene.Facts.Over ? "held, the battle over" : "held, nothing left to act";
            // While Start Early's director holds a shot of its own (Steady, from the tick before) for the last results, what's held is
            // where it takes the view: let go, the view stays there rather than going back to the shot held as the battle ended (the
            // archers' last second, 20° round and back, Nov 24).
            if (Steady && _scene.Facts.Over)
                _ended = Headed(over);
            _ended ??= Headed(over);
            return _ended.Value;
        }
        _ended = null;
        if (_scene.Current is not { } current)
        {
            Kind = "the original's";
            return originalShot;
        }
        if (Released)
        {
            Kind = "the original's, the player's hand on it";
            return originalShot;
        }
        if (Intro(current, originalShot) is { } intro)
            return intro;
        var acting = _scene.Controlled(current) || _scene.State is CombatState.Facing or CombatState.Action or CombatState.Cast or CombatState.Result
            or CombatState.Moving or CombatState.WaitIdle;
        if (!acting)
        {
            _plan = null;
            _volley = null;
            _walk = null;
            _walkServed = null;
        }
        if (_scene.State != CombatState.Turn && _scene.State != CombatState.TargetSpell)
            _framing = null;
        if (_scene.State != CombatState.Turn)
        {
            _ahead = null;
            _behind = null;
            _framingTo = null;
        }
        if (_scene.State != CombatState.TargetSpell)
            _spellAim = null;
        if (_scene.State != CombatState.TargetAttack)
        {
            // Backed out of a blow's aim to the turn: the turn stands on the aim's base, so the lean is let out and a turn made into
            // the aim isn't turned back (both edges of the mode seen, and entering again leans).
            if (_blowBase is { } left && _scene.State == CombatState.Turn && _scene.Current is { } backing)
                _stood = (Tuning.StandTicks, _scene.Centre(backing), left.Shot);
            ForgetBlowAim();
        }
        if (acting)
            return ActionShot(current, originalShot);
        var t = Tuning;
        switch (_scene.State)
        {
            case CombatState.PlaceArea when _scene.Facts.AreaMarker is { } marker:
            {
                Kind = "placing an area, from above";
                return AreaShot(current, aimed, marker);
            }
            case CombatState.TargetThrown:
                Kind = "aiming a throw";
                return Aimed(current, aimed, Ground(_scene.Facts.ThrownAim, current), 1, Rad(t.AimPitch));
            case CombatState.TargetSpell when _scene.Facts.Aim is { } reach:
                return SpellAim(current, reach);
            case CombatState.TargetAttack when _scene.Facts.Ranged:
                Kind = "aiming a ranged attack";
                return Aimed(current, aimed, Reticle(current), 1, Rad(t.AimPitch));
            case CombatState.TargetAttack:
                return BlowAim(current, originalShot);
            case CombatState.Turn:
                return TurnShot(current, originalShot);
            case CombatState.MenuSpells or CombatState.MenuItems or CombatState.TroubadourPrompt or CombatState.Pause
                when _motion is { } m:
                // The player choosing: the view holds where it is, rather than going to the original's close shot.
                Kind = "held while the player chooses";
                return m.Current;
        }
        NewSubjects();
        var owner = Owner() ?? current;
        _subjects.Add(_scene.Sphere(owner));
        if (owner != current && !_scene.Freed(current))
            _subjects.Add(_scene.Sphere(current));
        if (glide is { } g)
        {
            _subjects.Add(g.From);
            if (g.To is { } to)
                _subjects.Add(to);
        }
        // The shot shown, where it serves whoever the original's camera follows, rather than the original's chased.
        if (_motion is { } shown && _finder!.Serves(Headed(shown), _subjects))
        {
            Kind = "the shot shown, serving";
            return Headed(shown);
        }
        return Cleared(originalShot, _subjects, "the original's");
    }

    /// <summary>
    /// The battle's intro, its first turn the player's: the shot that turn opens on (<see cref="TurnShot"/>, from the bodies as they
    /// stand), from the first drawn tick, pushed out along its own line by <see cref="CameraTuning.IntroPush"/> of its distance and
    /// closing in as the fade in runs (<see cref="SceneFacts.IntroLeft"/>), eased so it arrives at rest as the turn opens. Placed, not
    /// chased: its yaw, pitch and aim don't move, and the turn opens on the shot already shown, with no cut and no ease. The fade in
    /// from black is the cut that says the turn is the player's. An AI's first turn, or no intro, is null: the shot as before.
    /// </summary>
    private Shot? Intro(Combatant current, Shot originalShot)
    {
        _intro = false;
        if (_scene.State != CombatState.Intro || _scene.Controlled(current) || _scene.Freed(current))
        {
            _introTotal = 0;
            return null;
        }
        _intro = true;
        var left = Math.Max(0, _scene.Facts.IntroLeft);
        _introTotal = Math.Max(_introTotal, left);
        var k = _introTotal <= 0 ? 0 : (float)left / _introTotal;
        var shot = TurnShot(current, originalShot);
        Kind = "the turn to come, pushing in";
        return shot with { Distance = shot.Distance * (1 + Tuning.IntroPush * k * k) };
    }

    /// <summary>Whether this tick is the intro's push in (<see cref="Intro"/>), and the ticks it began with.</summary>
    private bool _intro;

    private int _introTotal;

    /// <summary>Whether both sides still have someone on the field who can act.</summary>
    private bool Fighting()
    {
        var (party, enemies) = (false, false);
        foreach (var b in _scene.Bodies)
        {
            if (b.Freed || b.Dead || !b.Active)
                continue;
            party |= !b.Hostile;
            enemies |= b.Hostile;
        }
        return party && enemies;
    }

    /// <summary>
    /// Whether <paramref name="current"/> is the player's, in a lull with the enemies' field empty and reserves still to come
    /// (<see cref="SceneFacts.ReservesToCome"/>), the battle not over, and their turn open (not only watched, under Start Early).
    /// </summary>
    private bool PlayersLull(Combatant current) =>
        _scene.Facts is { Over: false, ReservesToCome: true } && !Watched && !_scene.Controlled(current) && !_scene.Freed(current);

    // ---------------------------------------------------------------------------------------------------------------------------
    // The original's shot, kept clear: where nothing else is shown

    /// <summary>
    /// The original's shot, turned, raised or drawn back where it hides a subject it holds behind a wall or a body. Whether it does is
    /// looked at every <see cref="CameraTuning.DecideEvery"/> ticks, and the change is given up once the original's shot has been clear
    /// <see cref="CameraTuning.ClearChecks"/> looks in a row.
    /// </summary>
    private Shot Cleared(Shot originalShot, List<ShotSubject> subjects, string kind)
    {
        var t = Tuning;
        var finder = _finder!;
        // It's judged by the subjects the original's shot holds; they're what it shows.
        var held = subjects.Where(s => ShotFraming.Holds(originalShot, s with { Radius = 0 }, t.Lens)).ToList();
        if (held.Count == 0)
            held = subjects.Take(1).ToList();
        if (++_sinceDecide >= t.DecideEvery)
        {
            _sinceDecide = 0;
            if (finder.HiddenWeight(originalShot, held) == 0)
            {
                if (_correction is not null && ++_clear >= t.ClearChecks)
                    _correction = null;
            }
            else
            {
                _clear = 0;
                if (_correction is not { } c || finder.HiddenWeight(finder.Corrected(originalShot, c, held), held) > 0)
                    _correction = finder.Clearing(originalShot, held) ?? _correction;
            }
        }
        Kind = _correction is null ? kind : kind + ", kept clear";
        return _correction is { } k ? finder.Corrected(originalShot, k, held) : originalShot;
    }

    // ---------------------------------------------------------------------------------------------------------------------------
    // The player's turn: low over the shoulder at the enemy they head for, and its pack

    /// <summary>
    /// The player's turn: low over the character's shoulder at the enemy they head for (<see cref="TargetCone"/>) and its pack, near the
    /// character, orbiting the pack as they go round it, every turn of it continuous. It opens on the enemy ahead, else the nearest within
    /// <see cref="CameraTuning.TargetRange"/>, held until they move or turn, so the opening shot isn't changed under the player before
    /// they've done anything. With no enemy ahead, it trails them on a leash as a third person's camera does, its aim leading them by how
    /// fast they go (<see cref="CameraTuning.LeadTime"/>). Its goal glides after the shot found here (<see cref="ShotGlide"/>).
    /// </summary>
    private Shot TurnShot(Combatant current, Shot originalShot)
    {
        var holding = Opener is not null && _opened && _opening is not null && _scene.State != CombatState.Intro;
        var found = TurnShotFound(current, originalShot);
        // Under the planner the opening's hold lasts through the tick the character first moves or turns: the opener's pose, nothing
        // carried; the follow camera takes the next tick (docs/battle-camera-design.md, section 16, slice 9's departure).
        if (holding && _opening is null && Opener is { } first && first(current, _motion is { } m0 ? Headed(m0) : found, _motion?.Current ?? found) is { } moved)
        {
            (_standHeld, _heldMoving) = (true, true);
            (_turnBy, _carried) = (0, 0);
            return moved.Pose;
        }
        // Under the planner, the turn's opening shot is the opener's (docs/battle-camera-design.md, section 11): from the turn opening till
        // the character first moves or turns (_opening), B's own found shot is that pose, so the cut and the shot held standing are both it.
        // Not in the intro, whose push in is this camera's own: the opener chooses as the turn opens, from the intro's shot shown.
        if (_opening is not null && _scene.State != CombatState.Intro && Opener is { } opener && opener(current, _motion is { } shownBy ? Headed(shownBy) : found, _motion?.Current ?? found) is { } chosen)
            found = chosen.Pose;
        _standHeld = false;
        // Standing still means a still camera: once the character has stood StandTicks, the shot as it was then is held while it holds
        // them and their target, so neither the aim's lead catching up, a re-framing for a body passing between, the slow close-in nor a
        // pack member fading moves it. Only one of them leaving the frame takes a new one.
        var me = _scene.Centre(current);
        var still = Flat(me - _stood.At) < 0.05f;
        _stood = still ? _stood with { Ticks = _stood.Ticks + 1 } : (0, me, null);
        if (_stood.Shot is null)
            _standHeldOf = [];
        // Only once the point the shot follows them by has caught up, so the carry it gave the view has died away.
        if (_stood.Ticks < (_opening is null ? Tuning.StandTicks : 1) || _stood.Shot is null && _opening is null && _followOf == current && _follow.Speed.Length() > 0.3f)
            return found;
        var lens = Tuning.Lens with { Margin = 1, Floor = 1 };
        // Under the planner the opening's pose stood in is held whatever this camera's own target (section 16).
        if (_stood.Shot is { } held && (Opener is not null && _opening is not null || Holds(held)))
        {
            (_turnBy, _carried) = (0, 0);
            // The framing over the shoulder kept as the shot held has it, so walking on the view goes on from there without a step.
            if (_behind is { } b && _framing is not null)
            {
                var t = Tuning;
                _framing = (Shot.Wrap(held.Yaw - b.Behind), Math.Clamp(held.Pitch, Rad(t.Pitches.Min()), Rad(t.Pitches.Max())));
                (_framingTo, _swing, _swung) = (null, null, 0);
            }
            else if (_ahead is { } a)
            {
                _ahead = (held.Yaw, a.Pitch, a.Distance);
                (_swing, _swung) = (null, 0);
            }
            Kind += ", standing";
            // Moved onto under the caps rather than ridden as a glide, whose springs' tail drifts on: the camera stops where it was
            // coming to rest.
            _standHeld = true;
            return Stood(held);
        }
        // Held where the camera comes to rest, if that holds them, so it stops as soon as it can rather than gliding on; the glide begins
        // again from the camera as it is.
        // Standing as the turn began, it's the turn's opening shot that's held, which the camera is already on its way to.
        // Not while a new framing is still being swung onto: held where the camera comes to rest then, the goal stepped back from the swing
        // to a camera still easing after it (1.1° of pitch in a tick, going round a pack), so it's held where the swing has it.
        var rest = _motion is { } m && _opening is null && _ahead is null && _swing is null && Headed(m) is var r
            && Vector3.Distance(r.Eye, me) <= Vector3.Distance(found.Eye, me) + 1 ? r : found;
        _stood = _stood with { Shot = Holds(rest) ? rest : found };
        _standHeldOf = _stood.Shot!.Value is var kept ? _subjects.Take(2).Select(s => ShotFraming.Holds(kept, s with { Radius = 0 }, lens)).ToArray() : [];
        _glided = false;
        return Stood(_stood.Shot!.Value);

        // Holds the character, and the target where the shot held it as it was taken.
        bool Holds(Shot shot) => ShotJudge.Serves(shot, _subjects.Take(2).Where((_, i) => i >= _standHeldOf.Length || _standHeldOf[i]).ToList(), new SightQuestion { Lens = lens });
    }

    /// <summary>The shot stood in, the turn's height taken from it, so walking on goes on from there without a step (<see cref="Height"/>).</summary>
    private Shot Stood(Shot shot)
    {
        if (_height is { } h)
            _height = h with { Pitch = shot.Pitch, Distance = shot.Distance };
        return shot;
    }

    /// <summary>Ticks a walked turn's low shot was cleared of a hidden character or target by standing to one side (<see cref="Height"/>), and by going higher.</summary>
    public int SideClears { get; private set; }

    /// <inheritdoc cref="SideClears"/>
    public int HighClears { get; private set; }

    /// <summary>Which of the character and the target the standing shot held as it was taken.</summary>
    private bool[] _standHeldOf = [];

    /// <summary>The character's heading the tick before, the way it points (<see cref="TurnShotFound"/>'s carry).</summary>
    private float? _headingWas;

    /// <summary>Where the character stood the tick before (<see cref="TurnShotFound"/>).</summary>
    private Vector3? _meWas;

    private Shot TurnShotFound(Combatant current, Shot originalShot)
    {
        var t = Tuning;
        var me = _scene.Centre(current);
        // What the shot is placed by: the point that follows them, so their stride doesn't jolt it.
        var anchor = _followOf == current ? _follow.At : me;
        var heading = _scene.Heading(current);
        // How far the character's heading turned since the tick before: the steering the orbit may carry (below).
        var headingYaw = MathF.Atan2(heading.X, heading.Y);
        var steered = _headingWas is { } hw ? MathF.Abs(Shot.Wrap(headingYaw - hw)) : 0;
        _headingWas = headingYaw;
        // Whether the character walks this tick, by its own body (the point the shot follows them by still moves a while after they stop).
        var walking = _meWas is { } mw && Flat(me - mw) > 0.005f;
        _meWas = me;
        // The most the speed the shot's turned at by itself changes in a tick.
        var speedUp = Rad(t.TurnAcceleration) / 3600;
        _candidates.Clear();
        var hostile = _scene.Hostile(current);
        foreach (var c in _scene.Bodies)
        {
            if (c.Hostile != hostile && !c.Freed && !c.Dead && c.Active)
                _candidates.Add(new TargetCandidate(c.Who, c.Centre));
        }
        var opening = !_opened;
        if (!_opened)
        {
            _opened = true;
            _opening = (me, heading);
            _cone.Pick(me, heading, _candidates, t, atOnce: true);
            if (Target is null && Nearest(current) is { } nearest && Flat(_scene.Centre(nearest) - me) <= t.TargetRange)
                _cone.Hold(nearest);
            _sinceDecide = int.MaxValue / 2;
            _framing = null;
            _framingTo = null;
        }
        else if (_opening is { } o && (Flat(me - o.At) > 0.05f || Vector2.Dot(heading, o.Heading) < MathF.Cos(Rad(2))))
        {
            _opening = null;
        }
        // A new target held: the shot isn't turned to it, and its framing is found again only if the one held doesn't show the character
        // and it.
        if (_opening is null && _cone.Pick(me, heading, _candidates, t, walking: walking))
            _sinceDecide = int.MaxValue / 2;
        NewSubjects();
        _subjects.Add(_scene.Sphere(current));
        // A target let go is still shot over the shoulder at for a moment (TrailAfter), so heading past one toward another doesn't put the
        // trailing shot between them, its aim flung about and back.
        var target = Target;
        if (target is not null)
            _letGo = 0;
        else if (_behind is { Target: var was } && !_scene.Freed(was) && _scene.Active(was) && !_scene.Dead(was) && ++_letGo < t.TrailAfter)
            target = was;
        if (target is null)
        {
            // A swing onto a framing over the shoulder left, the leash takes on its speed.
            if (_framing is not null)
                LeaveSwing();
            _framing = null;
            _framingTo = null;
            _behind = null;
            _shoulderDistance = null;
            // From the shot as the target was lost, low and near.
            var was = _motion?.Current ?? originalShot;
            _ahead ??= (was.Yaw, was.Pitch, was.Distance);
            // Trailed on a leash, as a third person's camera is: the eye stays where it is but for being drawn after the character, so a
            // step across the view turns it round after them, and walking on they come to be seen from behind; a step toward it or away
            // only draws it along. The turn's speed changes no faster than TurnAcceleration, from the orbit's as the target's let go, so
            // it neither starts nor stops hard.
            var leash = 0f;
            if (_motion is { } m && _followOf == current && _follow.Moved != Vector3.Zero)
            {
                var shown = m.Current;
                var eye = shown.Eye;
                var aimed = shown.Aim + _follow.Moved;
                var back = new Vector2(eye.X - aimed.X, eye.Z - aimed.Z);
                if (back.Length() > 0.5f)
                    leash = Shot.Wrap(MathF.Atan2(back.X, back.Y) - shown.Yaw);
            }
            _carried = Math.Clamp(leash, _carried - speedUp, _carried + speedUp);
            // A view cleared of what hides the character swung onto (SwingTime), turned with the leash.
            var swing = StepSwing();
            _turnBy = _lastTurn = _carried + swing.X;
            if (_turnBy != 0 || swing != Vector3.Zero)
            {
                var (y, p, d) = _ahead.Value;
                _ahead = (Shot.Wrap(y + _turnBy), p + swing.Y, d + swing.Z);
            }
            var lead = anchor + LeadBy(Leading(current));
            var follow = Ahead(lead);
            // A body or a wall hiding the character turns, raises or draws the view back, swung onto (taken at once as the turn opens),
            // and it stays so rather than swinging back.
            if (_swing is null && ++_sinceDecide >= t.DecideEvery)
            {
                _sinceDecide = 0;
                if (_finder!.HiddenWeight(follow, _subjects) > 0 && _finder.Clearing(follow, _subjects) is { } by)
                {
                    var cleared = _finder.Corrected(follow, by, _subjects);
                    var (y, p, d) = _ahead.Value;
                    if (opening)
                    {
                        _ahead = (cleared.Yaw, cleared.Pitch, cleared.Distance);
                        follow = Ahead(lead);
                    }
                    else
                    {
                        _swing = Swing(new Vector3(Shot.Wrap(cleared.Yaw - y), cleared.Pitch - p, cleared.Distance - d));
                        Intent.Swung = ("the character hidden, trailing", 0);
                    }
                }
            }
            Kind = "no enemy ahead, trailing them";
            return Height(follow, opening, current);
        }
        // A swing onto a view cleared with no enemy ahead left, the orbit takes on its speed.
        if (_ahead is not null)
            LeaveSwing();
        _ahead = null;
        _subjects.Add(_scene.Sphere(target));
        // The target's pack: the shot leads toward the middle of them all, and holds them while they're near.
        var at = _scene.Centre(target);
        // Each of the pack counted as far as it's in it, fading out over the last PackFade of ClusterRadius from the target, and held as
        // far as the character is near it too, over the last PackFade of PackRange: so a body comes into the framing and the aim's lead
        // bit by bit, rather than all at once, and the view doesn't jump as one does.
        var nearness = Fade(t.PackRange - Flat(at - me), t.PackFade);
        var near = nearness > 0;
        var (pack, weight, n) = (at, 1f, 1);
        _pack.Clear();
        foreach (var c in _candidates)
        {
            var other = (Combatant)c.Who;
            var inPack = Fade(t.ClusterRadius - Flat(c.At - at), t.PackFade);
            if (other == target || inPack <= 0)
                continue;
            if (inPack * nearness > 0)
                _pack.Add((other, inPack * nearness));
            pack += c.At * inPack;
            weight += inPack;
            n++;
        }
        _pairs.Clear();
        AddPair(current, target);
        var ahead = pack / weight;
        // Orbiting the target as the character goes round it: the way over their shoulder at it turns the shot with it straight away
        // (Turn), up to CarryTurn a second, that speed changing no faster than TurnAcceleration; not at all within StrikeRange of it, where
        // the way means little and swings wildly as they step about it, and coming in over ShoulderNear beyond; not while it's being let
        // go, and not by a new target's jump. What the shot isn't turned by goes into its framing, the offset from the way, so it isn't
        // caught up later: the view never turns hard to a target. The way to the target, not to its pack's middle: walking straight at one
        // at the pack's edge doesn't turn the view.
        var behind = Look(anchor, at);
        // Turned by the player's steering, not by the way to the target alone: the orbit carries no more of the way's turn than the
        // character's own heading turned (the user's note 921, Nov 26: walking a steady line past a pack, the view orbited 28° to keep the
        // target over the shoulder). Running round a pack turns the heading, and the view with it.
        var (change, most) = _behind is { } b
            ? (Shot.Wrap(behind - b.Behind),
                b.Target != target || _cone.Losing || _letGo > 0 ? 0
                    : MathF.Min(steered, Rad(t.CarryTurn) / 60) * Fade(Flat(at - anchor) - t.StrikeRange, t.ShoulderNear))
            : (0, 0);
        var carried = Math.Clamp(Math.Clamp(change, -most, most), _carried - speedUp, _carried + speedUp);
        Absorb(change - carried);
        // In a turn walked, held no farther than about the opening's distance (TurnReach): what that can't hold is let go.
        _frameBy = (anchor + LeadBy(Lead(anchor, ahead) - anchor),
            !opening && _height is { } turned ? MathF.Min(t.ShoulderDistance, turned.OpenDistance * t.TurnReach) : t.ShoulderDistance);
        // Held as far as each is: a body barely in the pack is drawn in toward the aim, so it asks the framing for little room.
        foreach (var (other, held) in _pack)
        {
            var sphere = _scene.Sphere(other);
            var aim = _frameBy.Aim!.Value;
            _subjects.Add(new ShotSubject(aim + (sphere.At - aim) * held, sphere.Radius * held) { Weight = t.ClusterWeight * held });
        }
        // Taken over the shoulder from the view the trailing left (it had no target), as it is: kept if it shows both.
        if (_framing is null && !opening && _motion is { } trailed)
            _framing = (Shot.Wrap(trailed.Current.Yaw - behind), Math.Clamp(trailed.Current.Pitch, Rad(t.Pitches.Min()), Rad(t.Pitches.Max())));
        // Found again only where the character or the target has left it or is hidden (a new target among them), and swung onto, so the
        // shot never steps as they walk, and a view that already shows both is kept however far off the middle they are.
        if (_framingTo is null)
        {
            var held = _framing;
            Frame(behind, force: false, judged: 2);
            if (held is { } h && _framing is { } found && found != h)
            {
                (_framingTo, _framing) = (found, h);
                _swing = Swing(new Vector3(Shot.Wrap(found.Offset - h.Offset), found.Pitch - h.Pitch, 0));
                Intent.Swung = (_framedWhy ?? "a new framing", 0);
                _hiddenFor = 0;
            }
        }
        // Swung onto along the smoothest way there (SwingTime), the shot turned with it as the orbit turns it, so the view doesn't trail in
        // after its goal.
        var eased = 0f;
        if (_framingTo is { } to && _framing is { } now)
        {
            var swing = StepSwing();
            eased = swing.X;
            _framing = _swing is null ? to : (Shot.Wrap(now.Offset + swing.X), now.Pitch + swing.Y);
            if (_swing is null)
                _framingTo = null;
        }
        var total = carried + eased;
        // Never turned round by itself to the front of a character who walks: no further than MostAcross from straight behind the way they
        // head, or than its last goal was, where they've turned toward it themselves (so turning them never turns it).
        // The turn back is taken from the framing, and the shot isn't carried past it.
        if (_behind is not null && Flat(_follow.Moved) > 1e-4f && heading.LengthSquared() > 1e-6f)
        {
            var back = MathF.Atan2(-heading.X, -heading.Y);
            var limit = MathF.Max(Rad(t.MostAcross), MathF.Abs(Shot.Wrap(Goal.Yaw - back)));
            var across = Shot.Wrap(behind + _framing!.Value.Offset - back);
            // Turned toward it no faster than stops there, so it's come to softly; already turning toward it faster, as they set off, as
            // far past it as it takes to stop.
            if (total != 0 && MathF.Sign(total) == MathF.Sign(across))
            {
                if (MathF.Sign(_lastTurn) == MathF.Sign(across))
                    limit = MathF.Max(limit, MathF.Abs(Shot.Wrap(across - total)) + _lastTurn * _lastTurn / (2 * speedUp) + MathF.Abs(_lastTurn) / 2);
                var fastest = Stopping(MathF.Max(0, limit - MathF.Abs(across)), speedUp);
                if (MathF.Abs(total) > fastest)
                {
                    var slowed = MathF.Sign(total) * fastest;
                    Absorb(total - slowed);
                    across = Shot.Wrap(across - (total - slowed));
                    total = slowed;
                }
            }
            if (MathF.Abs(across) > limit)
            {
                var by = MathF.Sign(across) * limit - across;
                Absorb(-by);
                if (MathF.Sign(by) == -MathF.Sign(total))
                    total = MathF.Abs(by) >= MathF.Abs(total) ? 0 : total + by;
            }
        }
        // Under Start Early's director, walking, the shot over the shoulder turns no faster than WalkTurnMost: what it isn't turned by goes
        // into its framing, so it's caught up as a steady follow, not a late swing (the user's 2857: 140° to 171° at up to 33°/s late in
        // Brenna's walk; up to 112°/s in the harness's fights).
        if (Mode is not null && Walking && MathF.Abs(total) > Rad(t.WalkTurnMost) / 60)
        {
            var steady = MathF.Sign(total) * Rad(t.WalkTurnMost) / 60;
            Absorb(total - steady);
            eased = Math.Clamp(eased, -MathF.Abs(steady), MathF.Abs(steady));
            total = steady;
        }
        _carried = total - eased;
        _turnBy = _lastTurn = total;
        _behind = (target, behind);
        ShoulderPack = n == 1 ? at : ahead;
        ShoulderFacing = _scene.Heading(current);
        Kind = n == 1 ? "over the shoulder" : near ? $"over the shoulder at a pack of {n}" : $"over the shoulder toward a pack of {n}";
        Intent.Behind = behind;
        Intent.Framing = Shot.Wrap(behind + _framing!.Value.Offset);
        Intent.FramingTo = _framingTo is { } towards ? Shot.Wrap(behind + towards.Offset) : null;
        var framed = FramedNow(behind);
        // Drawn back at once to hold what it must, but come in only slowly (ZoomInTime), so the view doesn't pump in and out as the
        // bodies shift about.
        // Not while they walk: walking toward a pack closed it 20% and it opened again as they stopped, the aim's lead and the pack's
        // framing settling (the user's note 706, Nov 22). The shot they stop in is the one they walked in, and comes in from there.
        // And not drawn back again for a little more room while everything it holds is still on the screen at the distance it stands:
        // as the walk set off or stopped, the aim's lead moving took the framing out a few tenths a tick, and back again, a pump of 20%.
        var moving = Flat(_follow.Moved) * 60 > t.WalkHoldsZoom;
        _shoulderDistance = _shoulderDistance is not { } stood ? framed.Distance
            : stood > framed.Distance ? moving ? stood : stood + (framed.Distance - stood) * (1 - MathF.Exp(-1f / 60 / MathF.Max(t.ZoomInTime, 1e-3f)))
            : framed.Distance <= stood * t.ShoulderSlack && HoldsAll(framed with { Distance = stood }) ? stood
            : framed.Distance;
        return Height(framed with { Distance = _shoulderDistance.Value }, opening, current);
    }

    /// <summary>
    /// The turn's one height (<see cref="_height"/>): the pitch and distance of the shot of a turn the player walks, whichever of the shot
    /// over the shoulder and the trailing shot it is. Set by the turn's opening shot; after it, <paramref name="shot"/>'s pitch and distance
    /// are goals it eases to, out at <see cref="CameraTuning.DrawBackPace"/> times <see cref="CameraTuning.ZoomInTime"/>'s pace and in at
    /// its own, the pitch at no more than <see cref="CameraTuning.TurnPitchRate"/>, so a change of kind as the character turns never steps
    /// the goal. And the character kept within <see cref="CameraTuning.ShoulderDistance"/> of the eye.
    /// </summary>
    private Shot Height(Shot shot, bool opening, Combatant current)
    {
        var t = Tuning;
        // Low: never above PreferredPitch + TurnRise, the opening too. A framing that holds a pack only from higher isn't raised for: what
        // the low shot doesn't hold is beyond the character, in depth, or not the shot's business (the bandits' 30° turns).
        var highest = Rad(t.PreferredPitch + t.TurnRise);
        // Where the low shot hides the target behind the character (or the character), the shot stands to one side of them rather than
        // climbing: its aim moved across the view, the character off the frame's middle, as over the shoulder does. Only where no step
        // to the side clears them does it go up, by another TurnRise at most.
        if (_finder is { } finder && _subjects.Count >= 2)
        {
            var pair = _subjects.Take(2).ToList();
            var low = shot with { Pitch = MathF.Min(shot.Pitch, highest) };
            if (finder.HiddenWeight(low, pair) > 0)
            {
                var f = low.Forward;
                var across = Vector3.Normalize(new Vector3(f.Z, 0, -f.X));
                Shot? side = null;
                foreach (var by in (float[])[0.6f, -0.6f, 1.2f, -1.2f, 1.8f, -1.8f])
                {
                    var moved = low with { Aim = low.Aim + across * by };
                    if (finder.HiddenWeight(moved, pair) == 0 && pair.All(p => ShotFraming.Holds(moved, p with { Radius = 0 }, t.Lens)))
                    {
                        side = moved;
                        break;
                    }
                }
                if (side is { } aside)
                {
                    shot = shot with { Aim = aside.Aim };
                    SideClears++;
                }
                else if (shot.Pitch > highest)
                {
                    highest = MathF.Min(shot.Pitch, Rad(t.PreferredPitch + 2 * t.TurnRise));
                    HighClears++;
                }
            }
        }
        if (opening || _height is not { } h)
        {
            shot = shot with { Pitch = MathF.Min(shot.Pitch, highest) };
            _height = (shot.Pitch, shot.Distance, shot.Pitch, shot.Distance);
            return shot;
        }
        const float tick = 1f / 60;
        var zoomIn = MathF.Max(t.ZoomInTime, 1e-3f);
        var pace = shot.Distance > h.Distance ? t.DrawBackPace / zoomIn : 1 / zoomIn;
        var distance = h.Distance + (shot.Distance - h.Distance) * (1 - MathF.Exp(-tick * pace));
        var rate = Rad(t.TurnPitchRate) * tick;
        var pitch = h.Pitch + Math.Clamp(MathF.Min(shot.Pitch, highest) - h.Pitch, -rate, rate);
        var held = shot with { Pitch = pitch, Distance = distance };
        var me = _scene.Centre(current);
        for (var i = 0; i < 3; i++)
        {
            var over = Vector3.Distance(held.Eye, me) - t.ShoulderDistance;
            if (over <= 0)
                break;
            held = held with { Distance = MathF.Max(t.MinDistance, held.Distance - over) };
        }
        _height = (held.Pitch, held.Distance, h.OpenPitch, h.OpenDistance);
        return held;
    }

    /// <summary>
    /// <paramref name="shot"/> stood back so <paramref name="body"/> is no nearer the eye than <see cref="CameraTuning.AboutLeast"/>: a
    /// spell's aim and a volley's hit, the body they're about at about 28% of the screen's height rather than 36 to 42% (the user's note
    /// 4123, Nov 22: "could be zoomed out a tad").
    /// </summary>
    private Shot Floored(Shot shot, Combatant body)
    {
        var least = Tuning.AboutLeast;
        for (var i = 0; i < 3; i++)
        {
            var near = Vector3.Distance(shot.Eye, _scene.Centre(body));
            if (near >= least - 0.01f)
                break;
            shot = shot with { Distance = shot.Distance + (least - near) };
        }
        return shot;
    }

    /// <summary>Whether a shot holds every one of its subjects on the screen, within the lens's margins.</summary>
    private bool HoldsAll(Shot shot) => ShotJudge.Serves(shot, _subjects, new SightQuestion { Lens = Tuning.Lens });

    /// <summary>
    /// A swing of <paramref name="by"/> (turn and pitch, radians, and distance) over <see cref="CameraTuning.SwingTime"/>, or longer where
    /// its turn or pitch would go faster than <see cref="CameraTuning.FramingTurn"/>: a minimum-jerk curve's fastest is 15/8 of its mean.
    /// </summary>
    private (Vector3 By, int Done, int Ticks) Swing(Vector3 by)
    {
        var t = Tuning;
        var time = MathF.Max(t.SwingTime, 1.875f * MathF.Max(MathF.Abs(by.X), MathF.Abs(by.Y)) / MathF.Max(Rad(t.FramingTurn), 1e-3f));
        return (by, 0, Math.Max(1, (int)MathF.Round(time * 60)));
    }

    /// <summary>
    /// A tick of the swing under way: how far it moves this tick along the minimum-jerk curve <c>10s³ − 15s⁴ + 6s⁵</c>, which starts and
    /// ends at rest with its acceleration nothing, the smoothest way from one framing to another in its time.
    /// </summary>
    private Vector3 StepSwing()
    {
        if (_swing is not { } w)
            return Vector3.Zero;
        var done = w.Done + 1;
        var step = w.By * (MinJerk((float)done / w.Ticks) - MinJerk((float)w.Done / w.Ticks));
        _swing = done >= w.Ticks ? null : w with { Done = done };
        _swung = step.X;
        return step;

        static float MinJerk(float s) => s * s * s * (10 + s * (-15 + 6 * s));
    }

    /// <summary>Drops the swing under way, its turn's speed taken on by the orbit or the leash.</summary>
    private void LeaveSwing()
    {
        if (_swing is not null)
            _carried += _swung;
        (_swing, _swung) = (null, 0);
    }

    /// <summary>How far in something is that's <paramref name="inside"/> its edge, 0 to 1 over the last <paramref name="over"/> of it, eased.</summary>
    private static float Fade(float inside, float over)
    {
        var s = Math.Clamp(inside / MathF.Max(over, 1e-3f), 0, 1);
        return s * s * (3 - 2 * s);
    }

    /// <summary>
    /// The fastest a turn may go, radians a tick, that slowing by <paramref name="slowing"/> a tick each tick still stops within
    /// <paramref name="room"/> radians.
    /// </summary>
    private static float Stopping(float room, float slowing) => slowing * (MathF.Sqrt(0.25f + 2 * room / slowing) - 0.5f);

    /// <summary>
    /// Turns the framing held over the shoulder, and the one it eases to, back by <paramref name="by"/> radians: the way over the shoulder
    /// has turned by it, and the shot doesn't.
    /// </summary>
    private void Absorb(float by)
    {
        if (by == 0)
            return;
        if (_framing is { } f)
            _framing = (Shot.Wrap(f.Offset - by), f.Pitch);
        if (_framingTo is { } g)
            _framingTo = (Shot.Wrap(g.Offset - by), g.Pitch);
    }

    /// <summary>
    /// How far the aim leads a character with no enemy ahead: where the point that follows them will be <see cref="CameraTuning.LeadTime"/>
    /// from now, no further than <see cref="CameraTuning.AimLeadMost"/>. So it's on them standing, a little ahead walking and more running,
    /// and eases back onto them as they stop, the point's speed doing so.
    /// </summary>
    private Vector3 Leading(Combatant current)
    {
        if (_followOf != current)
        {
            _rested = (null, Vector3.Zero);
            return Vector3.Zero;
        }
        var t = Tuning;
        var by = new Vector3(_follow.Speed.X, 0, _follow.Speed.Z) * t.LeadTime;
        var length = by.Length();
        by = length > t.AimLeadMost ? by * (t.AimLeadMost / length) : by;
        // Slowing the same way, the lead rests where it got to rather than easing back onto them as they stop (the user's, Nov 10: the
        // view wiggled back as Keelin stopped). Turned about or across, it follows the new way; it's on them as each turn begins.
        if (_rested.Of != current)
            _rested = (current, Vector3.Zero);
        var rest = _rested.Lead;
        if (by.LengthSquared() >= rest.LengthSquared()
            || by.Length() > t.LeadRestTurned && Vector3.Dot(by, rest) < MathF.Cos(Rad(t.LeadRestAngle)) * by.Length() * rest.Length())
            _rested = (current, by);
        return _rested.Lead;
    }

    /// <summary>The lead the aim rests at as a character slows (<see cref="Leading"/>), and whose it is.</summary>
    private (Combatant? Of, Vector3 Lead) _rested;

    /// <summary>
    /// The aim's lead from the point that follows the character in their turn, glided after <paramref name="wanted"/> as a critically damped
    /// spring (<see cref="CameraTuning.LeadSmoothing"/>): one lead, toward the pack over the shoulder or the way they go with no enemy
    /// ahead, so the aim neither jumps as one gives way to the other or the target changes, nor swings as they turn about.
    /// </summary>
    private Vector3 LeadBy(Vector3 wanted)
    {
        if (_leadBy is not { } by)
        {
            _leadBy = (wanted, Vector3.Zero);
            return wanted;
        }
        var w = 1 / MathF.Max(Tuning.LeadSmoothing, 1e-3f);
        var (x, y, z) = (by.At.X, by.At.Y, by.At.Z);
        var (vx, vy, vz) = (by.Speed.X, by.Speed.Y, by.Speed.Z);
        Smooth(ref x, ref vx, wanted.X, w);
        Smooth(ref y, ref vy, wanted.Y, w);
        Smooth(ref z, ref vz, wanted.Z, w);
        _leadBy = (new Vector3(x, y, z), new Vector3(vx, vy, vz));
        return _leadBy.Value.At;
    }

    /// <summary>The shot with no enemy ahead (<see cref="_ahead"/>) aimed at <paramref name="lead"/>, low and near, as far as holds the character.</summary>
    private Shot Ahead(Vector3 lead)
    {
        var t = Tuning;
        var (yaw, pitch, distance) = _ahead!.Value;
        pitch = Math.Clamp(pitch, Rad(t.Pitches.Min()), Rad(t.Pitches.Max()));
        var hold = ShotFraming.DistanceToHold(_subjects, lead, yaw, pitch, t.Lens);
        return new Shot(lead, yaw, pitch, Math.Clamp(MathF.Max(distance, hold), t.MinDistance, t.ShoulderDistance));
    }

    /// <summary>
    /// Finds the framing of <see cref="_subjects"/> over the shoulder (<paramref name="behind"/>) again where it's due: every look, at
    /// once once the framing held hides one (the character walking across its own sight line), or when <paramref name="force"/>d. Given
    /// <paramref name="judged"/>, only once the framing held hides or leaves out one of the first that many. A framing found replaces the
    /// one held only if it's better by <see cref="CameraTuning.SwitchMargin"/>.
    /// </summary>
    private void Frame(float behind, bool force, int? judged = null)
    {
        var t = Tuning;
        var finder = _finder!;
        if (_framing is not null && !force)
        {
            if (judged is { } k)
            {
                // Out of frame, found again at once; hidden, only once it has been for HiddenPatience, so a body passing between for a
                // moment doesn't swing the view.
                var shot = FramedNow(behind);
                string? outOf = null, hidden = null;
                for (var i = 0; i < Math.Min(k, _subjects.Count); i++)
                {
                    var who = i == 0 ? "the character" : i == 1 ? "the target" : "one held";
                    switch (ShotJudge.Fault(shot, _subjects[i], new SightQuestion { Lens = t.Lens, Sight = finder.Sight }))
                    {
                        case "out of frame":
                            outOf ??= $"{who} out of frame";
                            break;
                        case "hidden":
                            hidden ??= $"{who} hidden";
                            break;
                    }
                }
                _hiddenFor = hidden is null ? 0 : _hiddenFor + 1;
                _framedWhy = outOf ?? (_hiddenFor >= t.HiddenPatience ? hidden : null);
                if (_framedWhy is null)
                    return;
            }
            else if (++_sinceDecide < t.DecideEvery && finder.HiddenWeight(FramedNow(behind), _subjects) == 0)
            {
                return;
            }
        }
        _sinceDecide = 0;
        // Turning from where the view is headed costs, not from where it is: gliding, the goal it glides to. So a new framing carries on
        // the way the view goes rather than turning it back.
        var course = _glided ? Goal.Yaw : _from;
        var heldScore = _framing is not null && !force ? finder.Score(FramedNow(behind), _subjects, course, behind, _pairs) : float.NegativeInfinity;
        if (finder.Best(_subjects, course, behind, _pairs, _frameBy.Aim, _frameBy.Most, t.ShoulderYaws) is var (best, score)
            && score > heldScore + (_framing is null || force ? 0 : t.SwitchMargin))
            _framing = (Shot.Wrap(best.Yaw - behind), best.Pitch);
        _framing ??= (0, Rad(t.PreferredPitch));
    }

    /// <summary>The framing held, as a shot of <see cref="_subjects"/> over the shoulder (<paramref name="behind"/>).</summary>
    private Shot FramedNow(float behind) =>
        _finder!.Framed(_subjects, Shot.Wrap(behind + _framing!.Value.Offset), _framing.Value.Pitch, _frameBy.Most, _frameBy.Aim);

    /// <summary>
    /// What a shot over the shoulder of one at <paramref name="from"/> heading for <paramref name="to"/> aims at:
    /// <see cref="CameraTuning.AimLead"/> of the way across the ground, no further than <see cref="CameraTuning.AimLeadMost"/>.
    /// </summary>
    private Vector3 Lead(Vector3 from, Vector3 to)
    {
        var t = Tuning;
        var way = new Vector3(to.X - from.X, 0, to.Z - from.Z);
        var length = way.Length();
        return length < 1e-3f ? from : from + way / length * MathF.Min(t.AimLead * length, t.AimLeadMost);
    }

    /// <summary>Whether a combatant attacks from afar: a ranged weapon and a ranged action.</summary>
    internal static bool IsRanged(Combatant c) =>
        Battle.WeaponOf(c) is { } w && (w.Range > 0 || w.Missile is not null) && c.Action is CombatAction.Ranged or CombatAction.MeleeOrRanged;

    // ---------------------------------------------------------------------------------------------------------------------------
    // An action: one shot for all of it

    /// <summary>
    /// An action, an AI's turn or the player's once they've chosen: one shot holding where the body stands, where it walks to, whom it
    /// acts on and whom the original's camera follows, turned least from the shot now and the next player's turn's
    /// (<see cref="ShotFinder.Planned"/>), from the vantage's side. It's kept the whole action, and planned again only if one of those
    /// leaves it. The player's character walking, it's carried along with them. An AI walking, or fleeing, is shown from near where its
    /// walk ends, turned after it (<see cref="WalkShot"/>), and that walk's last shot is the one kept. While the AI thinks (state 8, before
    /// it has acted), the shot now stays. An action at someone further off, or a spell at an ally, is two shots instead
    /// (<see cref="Volley"/>).
    /// </summary>
    private Shot ActionShot(Combatant current, Shot originalShot)
    {
        if (Volley(current) is { } volley)
            return volley;
        var ai = _scene.Controlled(current);
        NewSubjects();
        _subjects.Add(_scene.Sphere(current));
        var to = Destination(current);
        if (to is { } d)
            _subjects.Add(new ShotSubject(d, _scene.Radius(current)));
        _acted.Clear();
        // One fleeing acts on no one, whoever it last had in mind.
        if (!_scene.Facts.Fleeing)
        {
            Acted(ai ? _scene.Facts.AiTarget : _scene.Facts.Target);
            foreach (var c in _scene.Facts.ChosenB)
                Acted(c);
        }
        foreach (var c in _acted)
            _subjects.Add(_scene.Sphere(c));
        if (Owner() is { } owner && owner != current && !_acted.Contains(owner))
            _subjects.Add(_scene.Sphere(owner));
        _pairs.Clear();
        foreach (var c in _acted)
            AddPair(current, c);
        // Planned within the lens's margins, it's kept while each is anywhere on the screen, or while no more are off it than the plan
        // couldn't help (one too far for any shot), and it's planned again at most every look.
        var screen = Tuning.Lens with { Margin = 1, Floor = 1 };
        // An AI walking: from near where its walk ends, turned after it, and once it's there, settling with the point that follows it
        // onto the walk's end for the rest of its action. Planned again if where it's going moves.
        // A walk the shot shown already serves (the walker, where it goes and whom it goes for all in it) is played in that shot.
        if (ai && to is not null && _walkServed != current && (_walk is not { } fresh || fresh.Who != current)
            && _motion is { } shownNow && _finder!.Serves(Headed(shownNow), _subjects))
        {
            _walkServed = current;
            var kept = Headed(shownNow);
            _plan = (current, kept);
            _planMissed = _subjects.Count(s => !ShotFraming.Holds(kept, s with { Radius = 0 }, screen));
            _sinceDecide = 0;
        }
        if (ai && _walkServed != current && _followOf == current && (to is not null || _walk is { } held && held.Who == current))
        {
            if (to is { } end && (_walk is not { } w || w.Who != current || Flat(w.To - end) > 1))
                _walk = PlanWalk(current, end);
            // Stopped, perhaps short of where it was going: its end framed again from the same way round where it stands, whom it acts
            // on held in it.
            if (to is null && _walk is { Arrived: false } stopped)
            {
                var planned = Shot.Of(stopped.EyeEnd, stopped.AimEnd);
                var framed = _finder!.Framed(_subjects, planned.Yaw, planned.Pitch);
                _walk = stopped with { To = _scene.Centre(current), EyeEnd = framed.Eye, AimEnd = framed.Aim, Last = null, Arrived = true };
            }
            var (was, walked) = (_walk!.Value.Last, WalkShot(current));
            if (was is { } from)
                _walkMoved = (from, walked);
            _plan = (current, walked);
            _planMissed = _subjects.Count(s => !ShotFraming.Holds(walked, s with { Radius = 0 }, screen));
            _sinceDecide = 0;
            Kind = (_scene.Facts.Fleeing ? "an AI's flight" : "an AI's walk") + (to is null ? ", ended" : ", turned after");
            return walked;
        }
        _walk = null;
        // The player's character walking, the shot is carried with them by the point that follows them, as their turn's is.
        if (to is not null && _followOf == current && !ai)
        {
            _tracking = true;
            if (_plan is { } carried && carried.Who == current)
                _plan = (current, carried.Shot with { Aim = carried.Shot.Aim + _follow.Moved });
        }
        var kind = ai ? "an AI's turn, planned" : to is null ? "the player's action, planned" : "the player's action, following the walk";
        if (_plan is { } p && p.Who == current
            && (_subjects.Count(s => !ShotFraming.Holds(p.Shot, s with { Radius = 0 }, screen)) <= _planMissed || ++_sinceDecide < Tuning.DecideEvery
                || _finder!.Serves(p.Shot, _subjects)))
        {
            Kind = kind;
            return p.Shot;
        }
        if (_plan is null && _scene.State == CombatState.AI)
        {
            Kind = "an AI's turn, thinking";
            return _motion?.Current ?? originalShot;
        }
        // Planned again, it keeps what the action has shown in view (where the body stood and was going), so the shot widens rather than swings.
        if (_plan is null)
            _shown.Clear();
        _shown.AddRange(_subjects.Take(to is null ? 1 : 2));
        if (Kept([.. _subjects, .. _shown]) is not { } shot)
        {
            if (_finder!.Planned([.. _subjects, .. _shown], _from, NextYaw(), _pairs, PlanPitches) is not var (planned, _))
                return originalShot;
            shot = planned;
        }
        else
        {
            kind += ", the shot shown kept";
        }
        _plan = (current, shot);
        _sinceDecide = 0;
        _planMissed = _subjects.Count(s => !ShotFraming.Holds(shot, s with { Radius = 0 }, screen));
        Kind = kind;
        return shot;
    }

    /// <summary>
    /// Plans how an AI's walk (or flight) to <paramref name="to"/> is shown, with <see cref="_subjects"/> as <see cref="ActionShot"/> made
    /// them: its end, the walker there with whom it acts on, framed from round the way it comes (<see cref="CameraTuning.WalkYaws"/>
    /// turned from straight ahead of it, the walker coming at the eye) at <see cref="CameraTuning.PlannedPitches"/>; its start, that eye
    /// moved back toward where it sets off by <see cref="CameraTuning.WalkPan"/> of the walk, no further than
    /// <see cref="CameraTuning.WalkPanMost"/>, aimed at the walker. The one seeing both best, whom it acts on seen beside it as it sets
    /// off if they can be, from the vantage's side, turning least from the shot now and to the next player's turn.
    /// </summary>
    private Walk PlanWalk(Combatant who, Vector3 to)
    {
        var t = Tuning;
        var finder = _finder!;
        var from = _follow.At;
        var way = to - from;
        var length = Flat(way);
        _ends.Clear();
        _starts.Clear();
        _ends.Add(new ShotSubject(to, _scene.Radius(who)));
        _starts.Add(new ShotSubject(from, _scene.Radius(who)));
        // After the walker and where it goes: whom it acts on and whom the original's camera follows.
        for (var i = 2; i < _subjects.Count; i++)
        {
            _ends.Add(_subjects[i]);
            _starts.Add(_subjects[i] with { Weight = t.ClusterWeight });
        }
        var ahead = length > 1e-3f ? MathF.Atan2(way.X, way.Z) : _from;
        var share = length > 1e-3f ? MathF.Min(t.WalkPan, t.WalkPanMost / length) : 0;
        var next = NextYaw();
        (Shot End, float Score)? best = null;
        var (tried, liked) = PlanPitches ?? (t.PlannedPitches, t.PlannedPitch);
        foreach (var dy in t.WalkYaws)
        {
            foreach (var p in tried)
            {
                var end = finder.Framed(_ends, Shot.Wrap(ahead + Rad(dy)), Rad(p));
                var start = Shot.Of(end.Eye + share * (from - to), Lead(from, to), end.Yaw);
                var score = finder.Seen(end, _ends, liked) + finder.Seen(start, _starts, liked) - finder.Sides(end, _pairs)
                    - t.TurnCost * MathF.Abs(Shot.Wrap(start.Yaw - _from)) - t.NextTurnCost * MathF.Abs(Shot.Wrap(end.Yaw - next));
                if (best is not { } b || score > b.Score)
                    best = (end, score);
            }
        }
        var chosen = best?.End ?? finder.Framed(_ends, ahead, Rad(liked));
        var rail = LayRail(who, from, to);
        return new Walk(who, from, to, chosen.Eye, chosen.Aim, share, rail, 0, 0, 0, 0, null);
    }

    /// <summary>
    /// Lays an AI's walk's rail (<see cref="_rail"/>) from <paramref name="from"/> along the corners its body will walk to
    /// <paramref name="to"/>, a point every <see cref="RailStep"/> at the height of its middle over the ground there, each the average of
    /// those within <see cref="CameraTuning.WalkRound"/> of it along the way (fewer near its ends, which stay put): so its corners are
    /// rounded and its rises smoothed. Returns its length.
    /// </summary>
    private float LayRail(Combatant who, Vector3 from, Vector3 to)
    {
        var facts = _scene.Facts;
        var radius = _scene.Radius(who);
        _corners.Clear();
        _corners.Add(new Vector2(from.X, from.Z));
        if (facts.Moving)
            _corners.Add(facts.Goal);
        foreach (var goal in facts.Queued)
            _corners.Add(goal);
        _corners.Add(new Vector2(to.X, to.Z));
        _railRaw.Clear();
        var y = from.Y;
        for (var i = 1; i < _corners.Count; i++)
        {
            var (a, b) = (_corners[i - 1], _corners[i]);
            var steps = (int)MathF.Ceiling(Vector2.Distance(a, b) / RailStep);
            for (var k = _railRaw.Count == 0 ? 0 : 1; k <= steps; k++)
            {
                var p = steps == 0 ? b : Vector2.Lerp(a, b, (float)k / steps);
                y = Height(p.X, p.Y, y - radius) + radius;
                _railRaw.Add(new Vector3(p.X, y, p.Y));
            }
        }
        // Resampled evenly along the way.
        _rail.Clear();
        _rail.Add(_railRaw[0]);
        var along = 0f;
        for (var i = 1; i < _railRaw.Count; i++)
        {
            var (a, b) = (_railRaw[i - 1], _railRaw[i]);
            var step = Vector3.Distance(a, b);
            while (step > 1e-5f && along + step >= RailStep * _rail.Count)
                _rail.Add(Vector3.Lerp(a, b, (RailStep * _rail.Count - along) / step));
            along += step;
        }
        if (Vector3.Distance(_rail[^1], _railRaw[^1]) > 1e-3f)
            _rail.Add(_railRaw[^1]);
        // Rounded: each the average of those either side of it, as many each side as it has.
        _railRaw.Clear();
        _railRaw.AddRange(_rail);
        var reach = (int)MathF.Round(Tuning.WalkRound / RailStep);
        for (var i = 1; i < _rail.Count - 1; i++)
        {
            var k = Math.Min(reach, Math.Min(i, _rail.Count - 1 - i));
            var sum = Vector3.Zero;
            for (var j = i - k; j <= i + k; j++)
                sum += _railRaw[j];
            _rail[i] = sum / (2 * k + 1);
        }
        return (_rail.Count - 1) * RailStep;
    }

    /// <summary>The rail's point <paramref name="along"/> its way.</summary>
    private Vector3 RailAt(float along)
    {
        if (_rail.Count < 2)
            return _rail.Count == 1 ? _rail[0] : Vector3.Zero;
        var at = Math.Clamp(along / RailStep, 0, _rail.Count - 1);
        var i = Math.Min((int)at, _rail.Count - 2);
        return Vector3.Lerp(_rail[i], _rail[i + 1], at - i);
    }

    /// <summary>
    /// How far along the rail a walker at <paramref name="at"/> is: where it's nearest them across the ground, of its stretch from a unit
    /// before <paramref name="from"/> to four after, and never back.
    /// </summary>
    private float Measure(Vector3 at, float from)
    {
        var (first, last) = (Math.Max(0, (int)((from - 1) / RailStep)), Math.Min(_rail.Count - 2, (int)((from + 4) / RailStep)));
        var (best, nearest) = (from, float.MaxValue);
        var p = new Vector2(at.X, at.Z);
        for (var i = first; i <= last; i++)
        {
            var (a, b) = (new Vector2(_rail[i].X, _rail[i].Z), new Vector2(_rail[i + 1].X, _rail[i + 1].Z));
            var ab = b - a;
            var s = ab.LengthSquared() < 1e-8f ? 0 : Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0, 1);
            var d = Vector2.DistanceSquared(a + ab * s, p);
            if (d < nearest)
                (best, nearest) = ((i + s) * RailStep, d);
        }
        return MathF.Max(best, from);
    }

    /// <summary>
    /// An AI's walk's shot this tick (<see cref="PlanWalk"/>), riding its rail (<see cref="_rail"/>): how far along it the walker is is
    /// measured from the point that follows them (whose spring takes out their stride), and the shot goes on along it tracking that, its
    /// place and speed a critically damped pair
    /// (<see cref="CameraTuning.WalkSmoothing"/>) that doesn't trail a steady walker, never back. Its eye is moved by the walk's share of how far that point of the rail is
    /// from where it ends, aimed along the rail ahead of it and coming onto what the end's aimed at as it nears it. So the view turns after
    /// the walker as they come, moving only a little, and the stride's unevenness, a body knocked aside and a corner don't shake it.
    /// Stopped, it's the end framed again round where they stand.
    /// </summary>
    private Shot WalkShot(Combatant who)
    {
        var t = Tuning;
        var w = _walk!.Value;
        if (w.Arrived)
        {
            var still = Shot.Of(w.EyeEnd, w.AimEnd, w.Last?.Yaw ?? _from);
            _walk = w with { Last = still };
            return still;
        }
        var measured = Measure(_followOf == who ? _follow.At : _scene.Centre(who), w.Measured);
        // Tracked as a critically damped pair, place and speed: the speed made up from what's left of the way to the walker, so a steady
        // walker isn't trailed, and their stride's bursts are smoothed away rather than passed on.
        var k = 1 / MathF.Max(t.WalkSmoothing, 1e-3f) / 60;
        var (gain, pull) = (2 * k - k * k, k * k);
        var guess = w.Along + w.AlongSpeed / 60;
        var left = measured - guess;
        var (along, speed) = (guess + gain * left, MathF.Max(0, w.AlongSpeed + pull * 60 * left));
        along = Math.Clamp(along, w.Along, w.Length);
        var pace = speed;
        var at = RailAt(along);
        var progress = w.Length < 1e-3f ? 1 : along / w.Length;
        var eased = progress * progress * (3 - 2 * progress);
        var eye = w.EyeEnd + w.Share * (at - w.To);
        var lead = RailAt(along + MathF.Min(t.AimLead * (w.Length - along), t.AimLeadMost));
        var aim = Vector3.Lerp(lead, at + (w.AimEnd - w.To), eased);
        var shot = Shot.Of(eye, aim, w.Last?.Yaw ?? _from);
        _walk = w with { Along = along, AlongSpeed = speed, Measured = measured, MeasuredSpeed = pace, Last = shot };
        var intent = Intent;
        for (var i = 0; i < _rail.Count; i += 4)
            intent.Rail.Add(_rail[i]);
        intent.Rail.Add(_rail[^1]);
        intent.EyeRail = (w.EyeEnd + w.Share * (_rail[0] - w.To), w.EyeEnd);
        intent.Along = along;
        return shot;
    }

    /// <summary>Adds a combatant to those an action acts on, if it's on the field and not already one.</summary>
    private void Acted(Combatant? c)
    {
        if (c is not null && !_scene.Freed(c) && c != _scene.Current && !_acted.Contains(c))
            _acted.Add(c);
    }

    /// <summary>Whom the original's camera follows, if it's on the field.</summary>
    private Combatant? Owner() => _scene.CameraOwner is { } o && !_scene.Freed(o) ? o : null;

    // ---------------------------------------------------------------------------------------------------------------------------
    // An arrow, a throw or a spell at someone further off: the loosing, then the hit

    /// <summary>
    /// An arrow, a throw, a flask or a spell at someone further than <see cref="CameraTuning.ReleaseDistance"/>, or a spell at an ally
    /// however near, from its facing to its result (states 6, 2, 3 and 4): two shots, each cut to. The loosing: low over the shoulder of the one who acts, near them, at whom
    /// they act on. The hit, once the missile has flown <see cref="CameraTuning.HitAt"/> of its way, or
    /// <see cref="CameraTuning.ReleaseBeat"/> ticks after the spell's visual starts at the caster's strike, but not before the loosing has
    /// been shown <see cref="CameraTuning.LoosingTicks"/>; or as the blow lands: the target close, three-quarters on from the vantage's
    /// side (<see cref="HitShot"/>). Null for anything else; a spell's next target is a volley of its own.
    /// </summary>
    private Shot? Volley(Combatant current)
    {
        var t = Tuning;
        var facts = _scene.Facts;
        if (_scene.State is not (CombatState.Facing or CombatState.Action or CombatState.Cast or CombatState.Result) || facts.Target is not { } target)
        {
            _volley = null;
            return null;
        }
        // A spell whose targets' hits are drawn at once (Start Early): the hit already holds them all, so its next target is no new one.
        if (_volley is { Hit: true } struck && struck.Who == current && struck.At != target && Together.Contains(target) && Together.Contains(struck.At))
        {
            Kind = "the hit, at the targets";
            return struck.Shot;
        }
        if (target == current)
        {
            // A spell that takes others lands on its caster too: that's shown close as well, cut to straight away, as it has no loosing.
            if (_volley is { } own && own.Who == current && own.At == current)
            {
                Kind = "the hit, at the target";
                return own.Shot;
            }
            if (facts.SelectedA != 0 || !facts.TargetInB || facts.SpellTargets <= 1)
            {
                _volley = null;
                return null;
            }
            _volley = (current, current, true, 0, 0, Floored(HitShot(current, current), current));
            _cutNow = true;
            Kind = "the hit, at the target";
            return _volley.Value.Shot;
        }
        if (_volley is not { } v || v.Who != current || v.At != target)
        {
            // A new one only for a target selected: in a walk's facing the target is the last action's.
            var spell = facts.SelectedA == 0 && facts.TargetInB;
            var missile = facts.TargetInA && (facts.Flight is not null || facts.Flask || facts.Ranged);
            // A spell at an ally is shown landing on them however near, as a buff's or a heal's effect is the point of it.
            var ally = spell && _scene.Hostile(target) == _scene.Hostile(current);
            if (_scene.Freed(target) || !spell && !missile || !ally && Flat(_scene.Centre(target) - _scene.Centre(current)) <= t.ReleaseDistance)
            {
                _volley = null;
                return null;
            }
            _volley = (current, target, false, 0, 0, Loosing(current, target));
            _cutNow = true;
        }
        var (who, at, hit, loosed, shown, shot) = _volley.Value;
        if (!hit)
        {
            shown++;
            if (facts.CastLoosed)
                loosed++;
            var flown = facts.Flight is { Length: > 0 } f && Vector3.Distance(f.Position, f.From) >= f.Length * t.HitAt;
            if ((flown || loosed > t.ReleaseBeat) && shown >= t.LoosingTicks || _scene.State == CombatState.Result)
            {
                shot = Floored(HitShot(current, target), target);
                hit = true;
                _cutNow = true;
            }
            _volley = (who, at, hit, loosed, shown, shot);
        }
        Kind = hit ? "the hit, at the target" : "loosing, over the shoulder";
        return shot;
    }

    /// <summary>The loosing: low over the shoulder of <paramref name="who"/>, near them, at <paramref name="at"/>, from the vantage's side.</summary>
    private Shot Loosing(Combatant who, Combatant at)
    {
        var t = Tuning;
        var (me, there) = (_scene.Centre(who), _scene.Centre(at));
        NewSubjects();
        _subjects.Add(_scene.Sphere(who));
        _subjects.Add(_scene.Sphere(at) with { Weight = t.ClusterWeight });
        _pairs.Clear();
        AddPair(who, at);
        var behind = Look(me, there);
        return _finder!.Best(_subjects, behind, behind, _pairs, Lead(me, there), t.ShoulderDistance)?.Shot
            ?? _finder.Framed(_subjects, behind, Rad(t.PreferredPitch), t.ShoulderDistance, Lead(me, there));
    }

    /// <summary>
    /// The hit: the target alone, close, looking along the way the missile came turned <see cref="CameraTuning.HitTurn"/> toward the
    /// vantage's side, so it's seen three-quarters on and the missile comes in from the side the loosing was shot from. A spell's other
    /// targets are left out, so each it lands on is shown close in its turn. On the caster themself, from the vantage.
    /// </summary>
    private Shot HitShot(Combatant who, Combatant at)
    {
        var t = Tuning;
        var there = _scene.Centre(at);
        NewSubjects();
        _subjects.Add(_scene.Sphere(at));
        // A spell whose targets' hits are drawn at once (Start Early): all of them, from the side this one would be seen from.
        if (Together.Contains(at))
        {
            foreach (var c in Together)
            {
                if (c != at && !_scene.Freed(c))
                    _subjects.Add(_scene.Sphere(c));
            }
        }
        if (who == at)
        {
            var from = _vantage is { } toward ? MathF.Atan2(toward.X - there.X, toward.Y - there.Z) : _from;
            return _finder!.Best(_subjects, from, from)?.Shot ?? _finder.Framed(_subjects, from, Rad(t.PreferredPitch));
        }
        var along = Look(_scene.Centre(who), there);
        var turn = Rad(t.HitTurn);
        var yaw = along + turn;
        if (_vantage is { } v)
        {
            // The eye on the vantage's side of the line the missile flew.
            var toward = new Vector2(v.X - there.X, v.Y - there.Z);
            yaw = Toward(along + turn) >= Toward(along - turn) ? along + turn : along - turn;

            float Toward(float y) => Vector2.Dot(new Vector2(MathF.Sin(y), MathF.Cos(y)), toward);
        }
        yaw = Shot.Wrap(yaw);
        return _finder!.Best(_subjects, yaw, yaw)?.Shot ?? _finder.Framed(_subjects, yaw, Rad(t.PreferredPitch));
    }

    // ---------------------------------------------------------------------------------------------------------------------------
    // The vantage: the side every shot is taken from

    /// <summary>
    /// Places the battle's vantage (<see cref="Vantage.Place"/>) as both sides are first on the field, again as a reserve comes onto it,
    /// and again once the line between the party's middle and the enemies' has turned <see cref="CameraTuning.VantageTurn"/> from the one
    /// it was placed for.
    /// </summary>
    private void PlaceVantage()
    {
        var (party, enemies) = (Vector2.Zero, Vector2.Zero);
        var (np, ne) = (0, 0);
        foreach (var c in _scene.Bodies)
        {
            if (c.Freed || c.Dead || !c.Active)
                continue;
            var at = new Vector2(c.Centre.X, c.Centre.Z);
            if (c.Hostile)
            {
                enemies += at;
                ne++;
            }
            else
            {
                party += at;
                np++;
            }
        }
        var was = _counts;
        _counts = (np, ne);
        if (np == 0 || ne == 0)
            return;
        var t = Tuning;
        var line = enemies / ne - party / np;
        var length = line.Length();
        if (length < 1e-3f)
            return;
        line /= length;
        var middle = (party / np + enemies / ne) / 2;
        // As it was placed: no reserve come on, the line not turned far, and the fight not moved off or drawn apart or together by more
        // than half the vantage's reach then (on the battle's first tick the party may still stand where trek left it).
        var drift = MathF.Max(t.VantageNearest, t.VantageReach * _vantageFor.Length) / 2;
        if (_vantage is not null && np <= was.Party && ne <= was.Enemies && Vector2.Dot(line, _vantageLine) >= MathF.Cos(Rad(t.VantageTurn))
            && Vector2.Distance(middle, _vantageFor.Middle) <= drift && MathF.Abs(length - _vantageFor.Length) <= drift)
            return;
        if (Vantage.Place(party / np, enemies / ne, _finder!.Field, _vantageSide, t) is not var (point, side))
            return;
        (_vantage, _vantageSide, _vantageLine, _vantageFor) = (point, side, line, (middle, length));
    }

    /// <summary>Adds the side two who deal with each other should be framed on, a party member and their enemy, the way the vantage sees them.</summary>
    private void AddPair(Combatant a, Combatant b)
    {
        if (_scene.Hostile(a) != _scene.Hostile(b) && _vantage is { } v && Vantage.Side(_scene.Centre(a), _scene.Centre(b), v) is { } side)
            _pairs.Add(side);
    }

    /// <summary>
    /// Where a body walks to: the last corner it's queued, or with none left the one it's heading for, on the ground; null if it isn't
    /// walking.
    /// </summary>
    private Vector3? Destination(Combatant c)
    {
        var facts = _scene.Facts;
        Vector2 goal;
        if (facts.Queued.Count > 0)
            goal = facts.Queued[^1];
        else if (facts.Moving)
            goal = facts.Goal;
        else
            return null;
        var y = _scene.Centre(c).Y;
        var radius = _scene.Radius(c);
        return new Vector3(goal.X, Height(goal.X, goal.Y, y - radius) + radius, goal.Y);
    }

    /// <summary>
    /// The yaw of the next player's turn's likely shot: over that character's shoulder at its nearest enemy. With no player's turn left in
    /// the round, the way from the party's middle to the enemies'.
    /// </summary>
    private float NextYaw()
    {
        foreach (var next in _scene.Facts.Upcoming)
        {
            if (!_scene.Controlled(next) && !_scene.Freed(next) && !_scene.Dead(next) && Nearest(next) is { } enemy)
                return Look(_scene.Centre(next), _scene.Centre(enemy));
        }
        var (party, enemies) = (Vector3.Zero, Vector3.Zero);
        var (np, ne) = (0, 0);
        foreach (var c in _scene.Bodies)
        {
            if (c.Freed || c.Dead)
                continue;
            if (c.Hostile)
            {
                enemies += c.Centre;
                ne++;
            }
            else
            {
                party += c.Centre;
                np++;
            }
        }
        return np > 0 && ne > 0 ? Look(party / np, enemies / ne) : _from;
    }

    /// <summary>The nearest of a combatant's enemies, alive and on the field.</summary>
    private Combatant? Nearest(Combatant of)
    {
        Combatant? nearest = null;
        var best = float.MaxValue;
        var (hostile, at) = (_scene.Hostile(of), _scene.Centre(of));
        foreach (var c in _scene.Bodies)
        {
            if (c.Hostile == hostile || c.Freed || c.Dead || !c.Active)
                continue;
            var d = Vector3.DistanceSquared(c.Centre, at);
            if (d < best)
            {
                best = d;
                nearest = c.Who;
            }
        }
        return nearest;
    }

    /// <summary>The yaw of a shot looking from <paramref name="from"/> toward <paramref name="to"/> across the ground.</summary>
    private static float Look(Vector3 from, Vector3 to)
    {
        var away = from - to;
        return MathF.Atan2(away.X, away.Z);
    }

    /// <summary>A way's length across the ground.</summary>
    private static float Flat(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Z * v.Z);

    // ---------------------------------------------------------------------------------------------------------------------------
    // Aiming

    /// <summary>An aim's shot (<see cref="ShotFinder.Aimed"/>), from the yaw the view had as the aim began.</summary>
    private Shot Aimed(Combatant c, (CombatState State, Combatant Who, float Yaw)? aimed, Vector3 reticle, float radius, float pitch) =>
        _finder!.Aimed(reticle, radius, AimYaw(c, aimed), pitch);

    /// <summary>The yaw the view had as the aim began, now the aim's.</summary>
    private float AimYaw(Combatant c, (CombatState State, Combatant Who, float Yaw)? aimed)
    {
        var yaw = aimed is { } a && a.State == _scene.State && a.Who == c ? a.Yaw : _from;
        _aiming = (_scene.State, c, yaw);
        return yaw;
    }

    /// <summary>
    /// An aim at a blow (state 9, not a ranged weapon's). Entering it always shows a quick move, the only sign the choosing began (the
    /// user's 992, Nov 28), and the least one that serves: from the view, at least <see cref="CameraTuning.AimEntryTurn"/> round toward
    /// the shot over the attacker's shoulder at the body under the cursor, the first yaw that way that holds them both and hides neither;
    /// where the view is already that near the shoulder, a lean in toward them instead (<see cref="Leaned"/>), so entering again and again
    /// never walks the view round. A body the cursor moves to that the aim's shot can't hold is found the same way from that shot; one it
    /// can is leaned to from the aim's base (<see cref="_blowBase"/>), and one aimed at before gets its shot again.
    /// </summary>
    private Shot BlowAim(Combatant current, Shot originalShot)
    {
        var t = Tuning;
        _aiming = (_scene.State, current, _from);
        NewSubjects();
        _subjects.Add(_scene.Sphere(current));
        if (Owner() is not { } cursor || cursor == current)
        {
            // No other body under the cursor (the cursor on the attacker, as an aim opened from the items menu can): the entry still
            // shows, a lean in toward the attacker, held while the cursor stays.
            Kind = "aiming a blow";
            if (_blowAim is { } self && self.Cursor == current)
                return _blowLean is { } leaning ? Lean(leaning) : self.Shot;
            var shown = _motion?.Current ?? originalShot;
            var leanedIn = Leaned(shown, current, current);
            (_blowBase, _blowAim, _blowLean) = ((shown, true), (current, leanedIn), (shown, leanedIn, 0));
            return Lean(_blowLean.Value);
        }
        _subjects.Add(_scene.Sphere(cursor));
        if (_blowAim is { } held && held.Cursor == cursor)
        {
            Kind = "aiming a blow, the shot held";
            return _blowLean is { } leaning ? Lean(leaning) : held.Shot;
        }
        var finder = _finder!;
        bool Fits(Shot k) => ShotJudge.Serves(k, _subjects, new SightQuestion { Lens = t.Lens, Sight = finder.Sight });
        // Where a lean had got to, else the shot held, so the cursor moving leans across from what's shown.
        Shot? from = _blowLean is { } was ? Lean(was) : _blowAim?.Shot;
        Shot LeanTo(Shot to, string kind)
        {
            _blowAim = (cursor, to);
            _blowShots[cursor] = to;
            _blowLean = (from ?? to, to, 0);
            Kind = kind;
            return Lean(_blowLean.Value);
        }
        // A body already aimed at through this aim: the same shot again (the user's note 9580, Nov 23: back out again).
        if (_blowShots.TryGetValue(cursor, out var again) && Fits(again))
            return LeanTo(again, "aiming a blow, the shot again");
        // The aim's base, leaned from afresh toward this body: always from the base, never from the last lean, which had closed the shot
        // 8% more on every target change, 6.00 to 3.40 over seven (the user's note 9192, Nov 23).
        if (_blowBase is { } b && Fits(b.Shot))
            return LeanTo(b.Lean ? Leaned(b.Shot, current, cursor) : b.Shot, "aiming a blow, the shot kept");
        // Entering, or a body the base can't hold: the least move from the view toward the shoulder that serves.
        var view = _blowBase?.Shot ?? _motion?.Current ?? originalShot;
        var (me, there) = (_scene.Centre(current), _scene.Centre(cursor));
        // The ideal: over the attacker's shoulder at that body, a little to its side as the turn's own shot is.
        _pairs.Clear();
        AddPair(current, cursor);
        var ideal = finder.Best(_subjects, view.Yaw, Look(me, there), _pairs, Lead(me, there), t.ShoulderDistance, t.ShoulderYaws)?.Shot
            ?? finder.Framed(_subjects, Look(me, there), Rad(t.PreferredPitch), t.ShoulderDistance, Lead(me, there));
        var toward = Shot.Wrap(ideal.Yaw - view.Yaw);
        var least = Rad(t.AimEntryTurn);
        // At the shoulder already: the move is the lean, closing in toward them both, where that holds them; else a turn.
        if (MathF.Abs(toward) <= least && Fits(view) && Leaned(view, current, cursor) is var leaned && !leaned.Equals(view))
        {
            _blowBase = (view, true);
            from ??= view;
            return LeanTo(leaned, "aiming a blow, leaned in");
        }
        // The nearest shot that holds them both and hides neither, by the whole move: at least AimEntryTurn round either way, at the
        // view's pitch or a little higher (AimEntryRise), which sees the target over the attacker's shoulder where a level shot has the
        // attacker in the way. The way toward the ideal is preferred where the two ways are within AimEntryPrefer of each other.
        var pitch = Math.Clamp(view.Pitch, Rad(t.PreferredPitch), Rad(t.AimEntryPitchMost));
        var towardWay = toward < 0 ? -1 : 1;
        var idealCost = MathF.Abs(toward) + MathF.Abs(ideal.Pitch - view.Pitch);
        var turned = LeastMove.Search(view.Yaw, view.Pitch, pitch, least, MathF.PI, Rad(t.AimEntryRise), Rad(t.AimEntryPitchMost),
            (yaw, p) => finder.Framed(_subjects, yaw, p, t.ShoulderDistance, Lead(me, there)), Fits, towardWay, Rad(t.AimEntryPrefer),
            idealCost - Rad(t.AimEntryPrefer))?.Shot;
        // Nothing nearer serves: the ideal itself. Leaned in too, so backing out to the turn lets the lean out and shows that edge.
        var shot = turned ?? ideal;
        _blowBase = (shot, true);
        // The pan into the aim eases the whole move, the lean with it.
        var leanedTo = Leaned(shot, current, cursor);
        from = leanedTo;
        return LeanTo(leanedTo, turned is null ? "aiming a blow, over the shoulder" : "aiming a blow, turned");
    }

    private void ForgetBlowAim()
    {
        (_blowAim, _blowLean, _blowBase) = (null, null, null);
        _blowShots.Clear();
    }

    /// <summary>
    /// The kept shot leaned toward the body under the cursor: its aim <see cref="CameraTuning.AimLeanAim"/> toward that body, its distance closer by <see cref="CameraTuning.AimLeanClose"/>, the same yaw and pitch; half as close, or not
    /// closer, where that wouldn't hold both on the screen above the conversation box, and none where even that wouldn't.
    /// </summary>
    private Shot Leaned(Shot kept, Combatant me, Combatant cursor)
    {
        var t = Tuning;
        // Toward the target, so the shift reads even where the shot is aimed between them already.
        var toTarget = _scene.Centre(cursor) - kept.Aim;
        var length = toTarget.Length();
        var shift = length > 1e-4f ? toTarget / length * MathF.Min(t.AimLeanAim, length) : Vector3.Zero;
        // The whole lean, else less closing in, else the aim's shift alone: each still enough to read.
        foreach (var (aim, close) in ((float, float)[])[(1, 1), (1, 0.5f), (1, 0)])
        {
            var leaned = kept with
            {
                Aim = kept.Aim + shift * aim,
                Distance = kept.Distance * (1 - t.AimLeanClose * close),
            };
            if (HoldsAll(leaned))
                return leaned;
        }
        return kept;
    }

    /// <summary>A tick of the lean: eased from where it was to the shot leaned over <see cref="CameraTuning.BlowLeanTicks"/>, then at rest.</summary>
    private Shot Lean((Shot From, Shot To, int Done) lean)
    {
        var ticks = Math.Max(1, Tuning.BlowLeanTicks);
        var done = Math.Min(lean.Done + 1, ticks);
        _blowLean = lean with { Done = done };
        var x = (float)done / ticks;
        return Blend(lean.From, lean.To, x * x * (3 - 2 * x));
    }

    /// <summary>A shot <paramref name="s"/> of the way from one to another: the aim along a line, the turn the short way round, the distance by proportion.</summary>
    private static Shot Blend(Shot from, Shot to, float s) =>
        new(Vector3.Lerp(from.Aim, to.Aim, s), Shot.Wrap(from.Yaw + Shot.Wrap(to.Yaw - from.Yaw) * s), from.Pitch + (to.Pitch - from.Pitch) * s,
            MathF.Exp(MathF.Log(from.Distance) + (MathF.Log(to.Distance) - MathF.Log(from.Distance)) * s));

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
        NewSubjects();
        const int points = 16;
        for (var i = 0; i < points; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / points);
            _subjects.Add(new ShotSubject(Ground(marker.Centre + new Vector2(cos, sin) * (marker.Radius + MarkerRim), c)));
        }
        return _finder!.Placed(centre, _subjects, yaw, pitch);
    }

    /// <summary>
    /// A spell aimed at targets (state 10): low, from the caster's way, at every target selected and the cursor's, and some of the
    /// spell's reach where it can: the point of its ring beyond the targets, the nearest of it to them
    /// (<see cref="CameraTuning.ReachWeight"/>), which a low shot sees just above them. The caster needn't be in it: the line in the box
    /// says who casts. Found again as the cursor or the selection changes.
    /// </summary>
    private Shot SpellAim(Combatant caster, AimMarker reach)
    {
        var t = Tuning;
        NewSubjects();
        _acted.Clear();
        // Every body the spell will affect as chosen so far and the one under the cursor, the caster among them where she is one of them
        // (an Endurance on herself and Brenna had framed Brenna alone: the user's note 7172, Nov 23), and not otherwise.
        void Affected(Combatant? c)
        {
            if (c is not null && !_scene.Freed(c) && !_acted.Contains(c))
                _acted.Add(c);
        }
        foreach (var c in _scene.Facts.ChosenB)
            Affected(c);
        Affected(Owner());
        var cursor = Owner() is { } o && o != caster ? o : null;
        var me = _scene.Centre(caster);
        var middle = me;
        if (_acted.Count == 0)
        {
            // At the caster themselves.
            _subjects.Add(_scene.Sphere(caster));
        }
        else
        {
            middle = Vector3.Zero;
            foreach (var c in _acted)
            {
                _subjects.Add(_scene.Sphere(c));
                middle += _scene.Centre(c);
            }
            middle /= _acted.Count;
        }
        _pairs.Clear();
        if (cursor is not null)
            AddPair(caster, cursor);
        var targets = _subjects.Count;
        // Its ring's nearest point to the targets: from its centre through their middle.
        var centre = _scene.Origin + new Vector3(reach.Centre.X, 0, reach.Centre.Y);
        var way = new Vector2(middle.X - centre.X, middle.Z - centre.Z);
        if (way.LengthSquared() < 1e-4f)
            way = -(_motion?.Current.LookXZ ?? Vector2.UnitY);
        var edge = reach.Centre + Vector2.Normalize(way) * reach.Radius;
        var ring = new ShotSubject(Ground(edge, caster) + new Vector3(0, 0.5f, 0), 0, t.ReachWeight);
        var behind = Flat(middle - me) > 0.25f ? Look(me, middle) : _from;
        _frameBy = (null, null);
        // The reach is shown only where it doesn't draw the shot far back from the targets: a wide spell's ring is far beyond them.
        var pitch = Rad(t.PreferredPitch);
        var alone = _finder!.Framed(_subjects, behind, pitch, float.MaxValue).Distance;
        var withRing = _finder.Framed([.. _subjects, ring], behind, pitch, float.MaxValue).Distance;
        var shown = withRing <= MathF.Max(alone, t.MinDistance) * t.ReachStretch;
        if (shown)
            _subjects.Add(ring);
        var key = (cursor, _scene.Facts.SelectedB, shown);
        Frame(behind, force: _spellAim != key);
        _spellAim = key;
        var shot = FramedNow(behind);
        // Where the reach can't be held with the targets after all, the targets alone.
        if (shown && _subjects.Take(targets).Any(s => !ShotFraming.Holds(shot, s with { Radius = 0 }, t.Lens)))
        {
            _subjects.RemoveAt(_subjects.Count - 1);
            shot = _finder.Framed(_subjects, shot.Yaw, shot.Pitch);
        }
        Kind = shown ? "aiming a spell, its targets and some of its reach" : "aiming a spell, its targets";
        _aiming = (_scene.State, caster, behind);
        return Floored(shot, cursor ?? caster);
    }

    /// <summary>What the player aims at: the body the cursor is on, or the caster's own.</summary>
    private Vector3 Reticle(Combatant current) => _scene.Centre(Owner() ?? current);

    /// <summary>A point of the grid on the ground, at the caster's height where none is found.</summary>
    private Vector3 Ground(Vector2 cell, Combatant c)
    {
        var at = _scene.Origin + new Vector3(cell.X, 0, cell.Y);
        return new Vector3(at.X, Height(at.X, at.Z, _scene.Centre(c).Y), at.Z);
    }

    private float Height(float x, float z, float fallback) => _finder?.Sight.GroundAt(x, z, fallback + 30) ?? fallback;

    private static float Rad(float degrees) => degrees * MathF.PI / 180;

    private static float Deg(float radians) => radians * 180 / MathF.PI;
}

/// <summary>What the watch does at a stop (docs/systems/cameras.md, "The watch").</summary>
public enum WatchMoveKind
{
    /// <summary>A slow turn about the aim.</summary>
    Orbit,

    /// <summary>A slow move in toward the subject, with at most a slight turn, handing over to an orbit once spent.</summary>
    Push,

    /// <summary>The aim following walkers, the eye trucking alongside with little turn.</summary>
    Pan,
}

/// <summary>A watch move: its kind, its way round (+1 anticlockwise from above, -1 the other), and its rate (degrees a second of turn; a push's, a share of the distance a second).</summary>
public readonly record struct WatchMove(WatchMoveKind Kind, int Sign, float Rate)
{
    public override string ToString() => Kind switch
    {
        WatchMoveKind.Push => $"push {Rate * 100:F0}%/s",
        _ => $"{Kind.ToString().ToLowerInvariant()} {(Sign >= 0 ? "+" : "-")}{Rate:F1}/s",
    };
}


/// <summary>A turn of the player's opening (<see cref="EnhancedCamera.Opened"/>).</summary>
/// <param name="Fresh">The character's own shot over the shoulder, found afresh.</param>
/// <param name="Shown">The shot shown, where it was headed.</param>
/// <param name="ShownKind">What the shot shown was (<see cref="EnhancedCamera.Kind"/> the tick before).</param>
/// <param name="First">The turn's first opening, rather than one come back to from a menu or an aim.</param>
/// <param name="Kept">Whether the shot shown was kept.</param>
public readonly record struct TurnOpening(Shot Fresh, Shot Shown, string ShownKind, bool First, bool Kept);
