using System.Globalization;
using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Recording;

namespace HBHT.Core.Combat;

/// <summary>
/// Start Early's director (piece C, docs/systems/cameras.md, "Start Early's director"): Camera: Enhanced filming the drawing, the recording
/// played back with overlapping turns, rather than the live battle. Under Combat Turns: Start Early it's always the camera, whatever the
/// Camera setting says.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it films.</b> Each drawn tick it reads a scene of the drawing (<see cref="CameraScene"/>): every body where it's drawn, and the
/// rest (whose turn, its state, whom it acts on, its walk, its missile, its aim) from the tick of the action it leads with: the turn the
/// player plays while it's open, else the oldest action still drawing its own ticks. Camera: Enhanced (<see cref="EnhancedCamera"/>) films
/// that as it films a battle played turn by turn: the player's turn over the shoulder, an AI's turn one shot planned for it, its walk from
/// near where it ends, the loosing and the hit, the aims and the player's hand on the camera.
/// </para>
/// <para>
/// <b>Beats first.</b> Every beat playing (damage, a miss, a defeat, an effect added), and every beat to come that the camera would take
/// about as long as is left to reach, is held besides (<see cref="EnhancedCamera.Reframe"/>): the enhanced camera's shot drawn back the
/// same way round to hold them too, else the shot holding them all nearest its way round (<see cref="BeatShots.Find"/>). So the camera
/// starts toward a hit early, under its acceleration's caps, and arrives as it lands. A beat to come, once planned toward, stays planned
/// toward till it strikes, and a move toward one that would be a cut waits for the beat's own cut. Should a beat about to strike still be
/// off the shot shown (<see cref="CameraTuning.BeatCutAhead"/>), it cuts to one holding it; never while the player walks.
/// </para>
/// <para>
/// <b>The outcome hold.</b> A result that strikes on the screen is held there for <see cref="StartEarlyPacing.OutcomeHold"/>: the shot it
/// struck in is kept, and the camera's own cuts wait, before it goes on to the next turn.
/// </para>
/// <para>
/// <b>Walkers.</b> A body walking in the drawing outside the action led with is held besides where it can be, drawn back to, till
/// <see cref="CameraTuning.WalkerAfter"/> after it stops, so the player sees where it went.
/// </para>
/// <para>
/// <b>The shot question.</b> Whether one shot can hold beats that play at once is <see cref="Framing"/>'s to answer, which the composer
/// asks as it schedules (<see cref="BattleComposer.Framing"/>): the director frames what it said could be held.
/// </para>
/// <para>
/// <b>The watch.</b> While no turn of the player's is live they only watch: the shot features what happens next stop by stop
/// (<see cref="WatchStop"/>), flown between under the caps with a gentle rise, and drifts about its aim (<see cref="EnhancedCamera.Mode"/>,
/// docs/systems/cameras.md, "The watch"): a still camera is the player's sign that they have the stick. The beats-first framing, the hold's
/// and brace's shots, the pin, a shot of its own and the walkers' draw-back above are how it frames under the player's control.
/// </para>
/// <para>
/// <b>The stick.</b> In a turn the player plays, drawn on the present, its camera is handed to the battle (<see cref="CombatCamera.Hand"/>),
/// so the stick, the free cursor and a placed area are read against what the player sees (<see cref="BattleDrawing"/>).
/// </para>
/// </remarks>
public sealed class BattleDirector
{
    private readonly Battle _battle;
    private readonly CameraScene _scene = new();
    private readonly BeatShots _shots;

    /// <summary>The beats held this tick: playing (<c>In</c> 0 or less, ticks since it struck) or to come (ticks till it strikes).</summary>
    private readonly List<(FramedBeat Beat, int In)> _beats = [];

    private readonly List<ShotSubject> _extra = [], _walkers = [], _sources = [], _all = [], _strikes = [], _playing = [], _must = [], _mustWhole = [];

    /// <summary>The beats to come planned toward, each held till it strikes, so whether it's held doesn't turn on where the camera is.</summary>
    private readonly HashSet<Beat> _planned = [], _stillComing = [];

    /// <summary>The beats seen to strike.</summary>
    private readonly HashSet<Beat> _struck = [];

    /// <summary>Each body's walk in the drawing: where it set off from, where it's drawn, and the drawn tick it last moved on.</summary>
    private readonly Dictionary<Combatant, (Vector3 From, Vector3 At, int Last, Vector3 Speed)> _walks = [];

    /// <summary>A shot cut to to hold the beats, kept while they play and it holds every beat held (<see cref="Reframe"/>).</summary>
    private Shot? _pin;

    /// <summary>A shot of its own taken to hold the beats, kept while it still holds them, so it doesn't swap with the goal it replaced.</summary>
    private Shot? _own;

    /// <summary>The outcome hold: the shot a result struck in, kept till the drawn tick given.</summary>
    private (Shot Shot, int Until)? _hold;

    /// <summary>The shot kept the moment before a result the shot shown sees strikes: chosen as that begins, and kept till it strikes.</summary>
    private Shot? _brace;

    /// <summary>How far the goal is drawn back for the walkers alone, kept while any walks (<see cref="Back"/>).</summary>
    private float? _back;

    /// <summary>The drawn tick the walkers' draw-back was taken on (<see cref="CameraTuning.WalkerKeep"/>).</summary>
    private int _backSince;

    /// <summary>The goal the draw-back was last laid over, a tick back: a goal not the same shot lets it go (<see cref="SameShot"/>).</summary>
    private Shot? _backGoal;

    /// <summary>
    /// Whether a turn of the player's opens this tick (<see cref="EnhancedCamera.Entering"/>) on a shot other than the goal before: its
    /// cut isn't widened for walkers. One opening on the same shot, eased to, keeps the draw-back it had.
    /// </summary>
    private bool _opening;

    /// <summary>The walkers a turn's opening let the draw-back go over, and when (<see cref="Back"/>).</summary>
    private readonly HashSet<Combatant> _letGo = [];
    private int _letGoAt = int.MinValue / 2;

    /// <summary>Drawn ticks after a turn's opening within which the walkers it let the draw-back go over aren't drawn back for: two seconds.</summary>
    private const int BackRetake = 120;

    /// <summary>Whether each walker held matters (<see cref="CameraTuning.WalkerMatters"/>), so is worth a draw-back beyond a cheap one.</summary>
    private readonly List<bool> _matters = [];

    /// <summary>Whom each walker held closes on (the body of the other side nearest where its walk ends, within <see cref="CameraTuning.WalkerMatters"/>), and whether it's moving.</summary>
    private readonly List<(Combatant Who, Combatant? On, bool Moving)> _closing = [];

    private int _drawn;

    /// <param name="battle">The battle drawn: its arena, which the shots look across.</param>
    public BattleDirector(Battle battle)
    {
        _battle = battle;
        _shots = new BeatShots(battle.World, CameraScene.FieldOf(battle), Camera.Tuning);
        Camera.Reframe = Reframe;
    }

    /// <summary>The camera it films with: Camera: Enhanced, reading the drawing.</summary>
    public EnhancedCamera Camera { get; } = new();

    /// <summary>Whether one shot can hold beats that play at once: the composer's question (<see cref="IBeatFraming"/>).</summary>
    public BeatShots Framing => _shots;

    /// <summary>Every number it works by, Camera: Enhanced's among them.</summary>
    public CameraTuning Tuning
    {
        get => Camera.Tuning;
        set
        {
            Camera.Tuning = value;
            _shots.Tuning = value;
        }
    }

    /// <summary>The action it leads with this tick, or null for none.</summary>
    public DrawnAction? Lead { get; private set; }

    /// <summary>How many times it has cut to keep a beat about to strike in shot.</summary>
    public int BeatCuts { get; private set; }

    /// <summary>How many ticks the enhanced camera's shot was drawn back to hold beats, and how many another was taken.</summary>
    public int Widened { get; private set; }

    public int Regrouped { get; private set; }

    /// <summary>How many outcome holds it began, and how many drawn ticks it held.</summary>
    public int Holds { get; private set; }

    public int Held { get; private set; }

    /// <summary>Drawn ticks a walker's walk's end was held besides it.</summary>
    public int EndsHeld { get; private set; }

    /// <summary>The beats held this tick: playing (<c>In</c> 0 or less) or to come (ticks till it strikes).</summary>
    public IReadOnlyList<(FramedBeat Beat, int In)> Beats => _beats;

    /// <summary>What it made of the enhanced camera's goal this tick, in a word, for tests and F3.</summary>
    public string Framed { get; private set; } = "";

    /// <summary>The bodies walking in the drawing held besides this tick.</summary>
    public IReadOnlyList<ShotSubject> Walkers => _walkers;

    /// <summary>Whether each of <see cref="Walkers"/> matters (<see cref="CameraTuning.WalkerMatters"/>).</summary>
    public IReadOnlyList<bool> WalkersMatter => _matters;

    /// <summary>Whether the player only watches this tick: no turn of theirs open and drawn on the present (the watch).</summary>
    public bool Watching => Camera.Watching;

    /// <summary>F3's line.</summary>
    public string Status
    {
        get
        {
            var playing = _beats.Count(b => b.In <= 0);
            var lead = Lead is { } a ? $"action {a.Index}{(a.Current is { } c ? $" ({c.Sheet.Name})" : "")}" : "nothing";
            var hold = _hold is { } h && h.Until >= _drawn ? $", holding the outcome {(h.Until - _drawn) / 60f:F1} s more" : "";
            return Camera.Status.Replace("camera: enhanced", "camera: Start Early's director", StringComparison.Ordinal) + "\n" +
                string.Create(CultureInfo.InvariantCulture,
                    $"director: leading {lead}; beats {playing} playing, {_beats.Count - playing} coming; walkers {_walkers.Count}{hold}; framed: {Framed}; drawn back {Widened}, regrouped {Regrouped}, beat cuts {BeatCuts}, holds {Holds}");
        }
    }

    /// <summary>The chain's driver, which has the picture while the player watches under <see cref="CameraTuning.Planner"/>.</summary>
    public CameraDriver Driver { get; } = new();

    /// <summary>The follow camera, which has the picture in the player's free turn under <see cref="CameraTuning.Planner"/> (section 11).</summary>
    public BattleFollow Follow { get; } = new();

    /// <summary>The aim's camera, which has the picture while a party member aims a blow under <see cref="CameraTuning.Planner"/> (section 12).</summary>
    public BattleAim Aim { get; } = new();

    /// <summary>
    /// A drawn tick (Start Early): films <paramref name="frame"/>, the drawing composed, and returns the camera drawn.
    /// </summary>
    /// <summary>
    /// Whether the player has the stick (docs/battle-camera-design.md, section 4): the battle waits on them, not for its end, in a turn
    /// the drawing has reached (none waits to open, and the drawing has caught up or the turn is drawn up to the present, as
    /// <see cref="BattleDrawing.TakesPresses"/> asks). Committed, or the battle decided, nobody has it: that's watching. The battle run
    /// ahead waiting on the player isn't their turn on the screen: a character's turn straight after their own is the composer's
    /// <see cref="BattleComposer.Live"/> with no <see cref="BattleComposer.Pending"/>, and Pending is null while an action before the
    /// turn is still unscheduled.
    /// </summary>
    public bool PlayerHasStick(BattleComposer composer) =>
        _battle.WaitsOnPlayer && !_battle.Over && composer.Pending is null && (composer.CaughtUp || composer.AtPresent);

    /// <summary>
    /// The body the aim's cursor is on, where the state drawn is one the aim takes (section 12): an attack's (a blow, a ranged attack, a
    /// potion or a healing skill on an ally), the camera's owner; a throw's free cursor (state 18), the body it sits on (set A's selection),
    /// else the one it last sat on, so the pose holds while the cursor is between bodies; a spell's (state 10, on one body or
    /// several, the cursor stepping through set B), the camera's owner, the caster on themselves having no pose of their own (the last
    /// shown holds). Not an area placed (state 11), whose reticle keeps the present camera's shot.
    /// </summary>
    private Combatant? AimCursor(Combatant aimer)
    {
        switch (_scene.State)
        {
            case CombatState.TargetAttack:
                return _scene.CameraOwner;
            case CombatState.TargetSpell:
                return _scene.CameraOwner;
            case CombatState.TargetThrown:
                // Its cursor is free on the ground and the stick steers it, camera-relative. A camera that pans as the cursor crosses
                // bodies turns the stick's meaning under the player's hand, and no fight or tape has exercised it: off till the user
                // is asked (CameraTuning.PlannerAimThrown), the old camera's aim meanwhile, as the area reticle's is.
                if (Tuning.PlannerAimThrown == 0)
                    return null;
                foreach (var slot in _battle.TargetsA.SelectedSlots.Reverse())
                {
                    if (_battle.Slots[slot] is { } on)
                        return on;
                }
                return Aim.Active && Aim.Of == aimer && Aim.For == CombatState.TargetThrown && Aim.Cursor is { } last ? last
                    : _battle.TargetsA.Cursor is var c && c >= 0 && c < _battle.Slots.Count ? _battle.Slots[c] : null;
            default:
                return null;
        }
    }

    /// <summary>
    /// Whether this tick's picture went through the present camera's own shot making (<see cref="EnhancedCamera"/>'s step and the
    /// director's shots around it), which slice 9 deletes (docs/battle-camera-design.md, section 14). Under the planner only a party
    /// member's turn opening and its standing hold still pass through it, showing the opener's pose.
    /// </summary>
    public bool OldShotMaking { get; private set; }

    public DrawnCamera Step(BattleComposer composer, BattleFrame frame)
    {
        OldShotMaking = false;
        var t = Tuning;
        var actions = composer.Actions;
        var d = _d = _drawn = composer.Drawn;
        // The turn the player plays while it's open; else the oldest action still drawing its own ticks, whose results come first; else
        // the newest drawing its tail.
        var lead = composer.Live;
        if (lead is null)
        {
            foreach (var a in composer.DrawingNow())
            {
                if (a.TickAt(d) <= a.Last)
                {
                    lead = a;
                    break;
                }
                lead = a;
            }
        }
        Lead = lead;
        // A spell cast at several targets, their hits drawn at once: its hit is one shot of them all, not each target close in its turn.
        Camera.Together.Clear();
        if (lead is { Parts.Count: > 1 })
        {
            foreach (var part in lead.Parts)
            {
                if (part.Target is { } target && !Camera.Together.Contains(target))
                    Camera.Together.Add(target);
            }
        }
        var tick = lead is null ? frame.Tick : Math.Clamp(lead.TickAt(d), Math.Max(lead.First, actions.Kept), actions.Last);
        // Over as drawn: the battle run ahead has its outcome, and the action drawing is its last (or none is).
        var facts = (actions[tick].Facts ?? SceneFacts.None) with
        {
            Over = SceneFacts.Decided(_battle) && (lead is null || actions.Actions.Count == 0 || ReferenceEquals(lead, actions.Actions[^1])),
        };
        _scene.Begin(_battle.World, CameraScene.FieldOf(_battle), _battle.Origin, facts);
        foreach (var b in frame.Bodies)
            _scene.Add(new SceneBody(b.Combatant, b.Centre, b.Combatant.Body.ScaledRadius, b.Heading, b.Standing));

        // The beats playing, and those to come that the camera would take about as long as is left to reach: once planned toward, held
        // till they strike, so that coming nearer doesn't let them go and send it back.
        _beats.Clear();
        var struckNow = new List<FramedBeat>();
        foreach (var f in composer.PlayingNow())
        {
            _beats.Add((f, f.Beat.From - f.Tick));
            if (_struck.Add(f.Beat))
                struckNow.Add(f);
        }
        var aim = Camera.Motion?.Current.Aim;
        _stillComing.Clear();
        // The result of the action led with, while the camera stages it (an AI's walk under way, a loosing shown), is the camera's to
        // come to: the walk's end frames whom it acts on, and the loosing gives way to the hit. Planned toward from the walk's wide
        // shot, it took a shot of its own on the target seconds before the throw left the hand (the user's, Nov 11).
        var staged = _staged = Camera.Staging ? lead : null;
        foreach (var (f, n) in composer.Coming(t.PlanMost))
        {
            _stillComing.Add(f.Beat);
            if (f.Beat.Action == staged && n > t.BeatCutAhead)
                continue;
            if (_planned.Contains(f.Beat) || n <= Ahead(f, aim))
            {
                _planned.Add(f.Beat);
                _beats.Add((f, n));
            }
        }
        _planned.IntersectWith(_stillComing);
        _extra.Clear();
        _sources.Clear();
        foreach (var (f, _) in _beats)
        {
            _extra.Add(BeatShots.Subject(f));
            if (f.Source is { } source && f.Beat.Source is { } who)
                _sources.Add(new ShotSubject(source, who.Body.ScaledRadius, t.SourceWeight));
        }
        if (_extra.Count == 0)
            _own = null;
        FindWalkers(composer, frame, lead, composer.Live, d);

        _strikes.Clear();
        _playing.Clear();
        _strikeIn = int.MaxValue;
        foreach (var (f, n) in _beats)
        {
            if (n >= 0 && n <= t.BeatCutAhead)
            {
                _strikes.Add(BeatShots.Subject(f));
                _strikeIn = Math.Min(_strikeIn, n);
            }
            else if (n < 0)
                _playing.Add(BeatShots.Subject(f));
        }

        // The chain's driver (docs/battle-camera-design.md, section 10, CameraTuning.Planner): while no turn of the player's is open it has
        // the picture, stepping the present camera's mover and showing through its FollowCamera; none of the director's shot making runs.
        // A turn opening, the present camera takes it from whatever pose it finds. Who has the stick is the battle's own account
        // (PlayerHasStick), not the composer's Live: Live is null through a battle's first turn (scheduled without being opened, the
        // driver orbiting while the player walked, tape 2026-11-29 session 468 to 2166), and set through the blow that ends the
        // battle (never closed, so the driver never saw the last strike, session 15282).
        // The follow camera (section 11): the player's turn open, the character moved since it opened (the opening shot is the present
        // camera's till then), no aim and no hand on the camera. Trek's camera writes the drawn camera, and the mover is kept on what it shows.
        // The aim (section 12): a party member aiming at one body (a blow, a ranged attack, a throw, a spell on one; AimCursor), one pose a target chosen as the menu opens, fixed till it closes; backed
        // out, it pans back to the pose it opened from before the follow camera or the opening takes the picture again.
        // The way the camera last moved, while the driver has the picture, for the next plan's start (rule 9).
        if (t.Planner != 0 && Camera.Motion is { } seen)
            Driver.Saw(seen, d, t);
        if (t.Planner != 0 && PlayerHasStick(composer) && _scene.Current is { } aimer && !_scene.Controlled(aimer) && Camera.Motion is { } aiming)
        {
            if (AimCursor(aimer) is { } cursor)
            {
                Driver.End();
                Follow.End();
                (_hold, _brace, _pin) = (null, null, null);
                Camera.Holding = false;
                var set = _scene.State == CombatState.TargetSpell ? _battle.TargetsB : _battle.TargetsA;
                var targets = new List<Combatant>();
                foreach (var slot in set.Order.Append(set.Cursor))
                {
                    if (slot >= 0 && slot < _battle.Slots.Count && _battle.Slots[slot] is { } c && !targets.Contains(c))
                        targets.Add(c);
                }
                if (!targets.Contains(cursor))
                    targets.Add(cursor);
                // A spell's pose sees the bodies chosen as the menu opens too, its affected (section 12).
                var affected = _scene.State == CombatState.TargetSpell ? _scene.Facts.ChosenB : null;
                var aimed = WallTimes.Start();
                var aimShown = Aim.Step(aimer, _scene.State, targets, cursor, aiming, () => Driver.FieldFor(_battle, composer, t), composer.Timeline().Now, t, affected);
                WallTimes.Stop(WallTimes.Part.Aim, aimed);
                Camera.Aimed(aimShown, Aim.Line, [_scene.Sphere(aimer), _scene.Sphere(cursor)]);
                var placed = Camera.Camera;
                return new DrawnCamera(placed.Position, placed.Aim, placed.LookXZ);
            }
            if (_scene.State == CombatState.Turn && Aim.Active && Aim.Of == aimer && Aim.Return(aiming, !_battle.StickCentred, t, out var back))
            {
                Follow.End();
                Camera.Aimed(back, Aim.Line, [_scene.Sphere(aimer)]);
                var placed = Camera.Camera;
                return new DrawnCamera(placed.Position, placed.Aim, placed.LookXZ);
            }
        }
        // Committed mid-pan: the pan isn't broken off (rules 9 and 10). The sequence rides it to the aim's pose chosen and plans from there.
        if (t.Planner != 0 && Aim.Active && !Aim.Returning && !PlayerHasStick(composer))
            Driver.Offer(Aim.Lead());
        Aim.End();

        if (t.Planner != 0 && PlayerHasStick(composer) && _scene.State == CombatState.Turn && _scene.Current is { } mine && !_scene.Controlled(mine)
            && Camera.TurnOf == mine && !Camera.Opening && !Camera.Released && Camera.Motion is { } followed)
        {
            Driver.End();
            (_hold, _brace, _pin) = (null, null, null);
            Camera.Holding = false;
            var followedAt = WallTimes.Start();
            Follow.Step(Camera.Camera, followed, _scene, mine, _scene.Centre(mine), _scene.Heading(mine), !_battle.StickCentred, t);
            WallTimes.Stop(WallTimes.Part.Follow, followedAt);
            Camera.Intent.Moved = (Follow.Line, 0);
            var placed = Camera.Camera;
            return new DrawnCamera(placed.Position, placed.Aim, placed.LookXZ);
        }
        Follow.End();

        // The battle's intro (sections 10 and 11): under the planner its first picture is the planner's, nothing of the shot making below.
        // A party member's first turn: one push in onto the turn's opening, chosen now, arriving at rest as the fade in ends, so the
        // turn opens on it uncut. Any other first action: the driver's first plan, from a free start, drawn from this tick.
        if (t.Planner != 0 && frame.State == CombatState.Intro && _scene.Current is { } firstTurn && !_scene.Controlled(firstTurn) && !_scene.Freed(firstTurn))
        {
            Driver.End();
            var introAt = WallTimes.Start();
            var pushed = Driver.Intro(firstTurn, _scene.Facts.IntroLeft, composer, _battle, t);
            WallTimes.Stop(WallTimes.Part.Intro, introAt);
            if (pushed is { } intro)
            {
                (_hold, _brace, _pin) = (null, null, null);
                Camera.Holding = false;
                Camera.Start(_scene, intro.Pose);
                var (aimSpeed, yawSpeed, pitchSpeed, distanceSpeed) = CameraDriver.Speeds(intro.Pose, intro.Next);
                Camera.Motion!.Take(intro.Pose, aimSpeed, yawSpeed, pitchSpeed, distanceSpeed);
                Camera.Aimed(intro.Pose, $"intro: pushing in onto {firstTurn.Sheet.Name}'s opening, {_scene.Facts.IntroLeft} ticks left", [_scene.Sphere(firstTurn)]);
                var placed = Camera.Camera;
                return new DrawnCamera(placed.Position, placed.Aim, placed.LookXZ);
            }
        }
        // A battle whose first action is watched: the driver's first plan from a free start, on the first drawn tick its timeline holds a
        // moment. Before that (the run ahead fills in the first action's parts over the intro's first five or six drawn ticks, the fade
        // in from black at 2% to 8%), there's nothing to plan and the original's camera is shown as it is, as Camera: Original would.
        if (t.Planner != 0 && Camera.Motion is null && !PlayerHasStick(composer))
        {
            var openAt = WallTimes.Start();
            var first = Driver.Open(composer, _battle, t);
            WallTimes.Stop(WallTimes.Part.Open, openAt);
            if (first is not { } opened)
                return facts.Original;
            WallTimes.Once("the first plan at once", openAt);
            Camera.Start(_scene, opened);
        }
        if (t.Planner != 0 && !PlayerHasStick(composer) && Camera.Motion is { } driven)
        {
            (_hold, _brace, _pin) = (null, null, null);
            Camera.Holding = false;
            Camera.Direct(true);
            var drivenAt = WallTimes.Start();
            var goal = Driver.Step(composer, _battle, driven, t, out var cutNow);
            WallTimes.Stop(WallTimes.Part.Driver, drivenAt);
            Camera.Driven(goal, cutNow, Driver);
            FillIntent();
            var placed = Camera.Camera;
            return new DrawnCamera(placed.Position, placed.Aim, placed.LookXZ);
        }
        Driver.End();
        // The rest of the player's turn (section 4): the opening's hold, a menu, the hand on the camera, a throw's or an area's aim.
        if (t.Planner != 0)
        {
            (_hold, _brace, _pin) = (null, null, null);
            Camera.Holding = false;
            Camera.Hold(_scene, facts.Original, composer.Live is null, (who, last, now) =>
            {
                var openingAt = WallTimes.Start();
                var opening = Driver.Opening(who, last, now, composer, _battle, t);
                WallTimes.Stop(WallTimes.Part.Opening, openingAt);
                return opening;
            });
            var placed = Camera.Camera;
            return new DrawnCamera(placed.Position, placed.Aim, placed.LookXZ);
        }

        if (_hold is { } h && h.Until < d)
            _hold = null;
        // The outcome hold: a result that strikes on the screen, seen, keeps the shot it strikes in a moment, from this tick, so nothing
        // the camera would do this tick takes it away. Not in a turn the player has the stick in, which the composer opens only once the
        // results before it have been held.
        if (struckNow.Count > 0 && composer.Live is null && Camera.Motion is { } shown && Camera.Finder is { } sight)
        {
            if (struckNow.All(f => ShotJudge.Serves(shown.Current, [BeatShots.Subject(f)], _shots.Seen(sight.Sight))))
            {
                // Where it's headed, if that holds them as well; else where it comes to rest, slowing from here; else where it is.
                // Kept where it was while it moved, it slid past the shot held and came back (the user's overshoot, Nov 11).
                var rest = shown.Rest;
                var keep = struckNow.All(f => ShotJudge.Serves(Camera.Goal, [BeatShots.Subject(f)], _shots.Seen(sight.Sight))) ? Camera.Planned
                    : struckNow.All(f => ShotJudge.Serves(rest, [BeatShots.Subject(f)], _shots.Seen(sight.Sight))) ? rest : shown.Current;
                _hold = (keep, Math.Max(d + composer.Pacing.OutcomeHold, _hold?.Until ?? 0));
                Holds++;
                Camera.Intent.Moved = ("holding the outcome", -1);
            }
        }
        // A result about to strike that the shot shown already sees: it's kept still till it strikes, so nothing takes it off the screen
        // in the moment before (the hold then follows).
        if (_hold is null && _strikes.Count > 0 && Camera.Motion is { } braced && Camera.Finder is { } braceSight
            && ShotJudge.Serves(braced.Current, _strikes, _shots.Seen(braceSight.Sight)))
        {
            // Chosen once and kept: where it was headed, if that sees them too, so a move under way carries on to its end; else where
            // it comes to rest, slowing from here; else where it is.
            _brace ??= ShotJudge.Serves(Camera.Goal, _strikes, _shots.Seen(braceSight.Sight)) ? Camera.Planned
                : braced.Rest is var resting && ShotJudge.Serves(resting, _strikes, _shots.Seen(braceSight.Sight)) ? resting : braced.Current;
        }
        else
        {
            _brace = null;
        }
        Camera.Holding = _hold is not null || _brace is not null;
        if (_hold is not null)
            Held++;

        if (Camera.Intent.Moved is { } moved)
            Camera.Intent.Moved = moved with { Ago = moved.Ago + 1 };
        // The watch (docs/systems/cameras.md, "The watch"): no turn of the player's open on the present, they only watch. The shot
        // features what happens next, stop by stop, flown between, and drifts, so long as it still holds what the stop holds.
        Camera.Direct(composer.Live is null);
        // Not over walkers it holds: the drift took the shot off them (the rats' walkers inside 77% of their stops, from 98%).
        Camera.TurnPending = composer.Pending is not null && _walkers.Count == 0;
        Camera.TravelCap = null;
        // While the player only watches, every turn about the aim is a move, not a whip: B's own shots between stops (an AI's turn's,
        // its walk's) too, which swung at up to 90°/s.
        var watching = Camera.Mode == ViewMode.Watch;
        Camera.TurnCap = watching ? t.StopTurnAcceleration : null;
        Camera.TurnTop = watching ? t.StopTurnSpeed : null;
        Camera.Move = null;
        // While the run-ahead is still looking for what comes next (BattleComposer.Looking), or a turn of the player's opens within
        // WatchQuiet, the watch sets off on no new shot for what isn't a result (docs/systems/cameras.md, "The watch", a turn's opening).
        // Looking found a turn of the player's that waits to open (its walkers and beats still drawing): quiet on till it opens, within
        // the same LookingMost of the quiet's start.
        _lookingNow = watching && composer.Looking;
        _lookingFor = !watching ? 0
            : composer.Looking || _lookingFor > 0 && composer.TurnOpensIn(t.LookingMost) is not null ? _lookingFor + 1 : 0;
        _quiet = watching && (_lookingFor is > 0 && _lookingFor <= t.LookingMost || t.WatchQuiet > 0 && composer.TurnOpensIn(t.WatchQuiet) is not null);
        Camera.Stopped = Camera.Mode == ViewMode.Watch && PlanStop(composer, frame, d);
        if (!Camera.Stopped)
        {
            // The last result's stop's shot is kept for the next at the same place while the player watches (KeptInPlace); a turn of
            // theirs between lets it go.
            _lastKept = composer.Live is not null ? null : _stop is { Shot: { } ls } ? ls : _lastKept;
            (_stop, _rise, _stopPitch) = (null, 1, null);
        }
        Camera.DriftSees ??= shot => Camera.Finder is null
            || (Camera.Stopped && _stop is { } stop ? ShotJudge.Serves(shot, stop.Bodies, Seen) && ShotJudge.Serves(shot, stop.Bodies, Centred) : DriftKeeps(shot, _extra) && DriftKeeps(shot, _walkers));
        // Under the planner, a turn opens on the scorer's opening shot (docs/battle-camera-design.md, section 11), chosen by the driver.
        Camera.Opener = t.Planner == 0 ? null : (who, last, now) =>
        {
            var openingAt = WallTimes.Start();
            var opening = Driver.Opening(who, last, now, composer, _battle, t);
            WallTimes.Stop(WallTimes.Part.Opening, openingAt);
            return opening;
        };
        OldShotMaking = true;
        Camera.Step(_scene, facts.Original, null);
        // A result cut to (a volley's hit, a spell landing on an ally among them) is held in its shot a whole outcome hold from the cut.
        if (Camera.HitCut && composer.Live is null && Camera.Motion is { } hit)
        {
            _hold = (hit.Current, Math.Max(d + composer.Pacing.OutcomeHold, _hold?.Until ?? 0));
            Holds++;
        }

        // A beat about to strike off the shot shown or hidden in it, or one playing off it: cut to a shot holding it, and every beat
        // playing if it can, and keep that till they've played (the pin). Never while the player walks: as their turn opens, before they
        // move, it may.
        if (_strikes.Count == 0 && _playing.Count == 0)
            _pin = null;
        var mayCut = !Camera.Released && (!Camera.Walking || Camera.Opening);
        ArrivingWhy = Camera.Motion is { } am && _stop?.Shot is { } ab
            ? $"stopped {Camera.Stopped}, moving {am.Moving}, aim {Ground(ab.Aim - am.Current.Aim):F1}, yaw {(Shot.Wrap(ab.Yaw + Camera.DriftAngle - am.Current.Yaw)) * 180 / MathF.PI:F0}, pitch {(ab.Pitch - am.Current.Pitch) * 180 / MathF.PI:F0}"
            : "";
        // Watching, a beat the move under way will have on the screen and seen as it strikes isn't cut to: the camera keeps turning and
        // arrives in the hold (a hard cut says a party member's turn is the player's). On the strike's own tick the shot shown is asked,
        // so what strikes is still on the screen and unhidden as it strikes, cut to or not.
        var willSee = composer.Live is null && _strikes.Count > 0 && _strikeIn >= 1 && _strikeIn != int.MaxValue
            && Camera.Motion is { } ahead && Camera.Finder is { } aheadSight
            && ShotJudge.Serves(Ahead(ahead, _strikeIn), _strikes, _shots.Seen(aheadSight.Sight)) && ShotJudge.Serves(Ahead(ahead, _strikeIn), _strikes, Seen)
            && ShotJudge.Serves(Ahead(ahead, _strikeIn), _strikes, OnFrame with { Lens = Tuning.Lens with { Margin = Tuning.Lens.Margin * t.WatchCutMargin } });
        if (willSee)
            CutsSpared++;
        if (mayCut && !willSee && Camera.Motion is { } m && Camera.Finder is { } finder
            && (_strikes.Count > 0 && !ShotJudge.Serves(m.Current, _strikes, _shots.Seen(finder.Sight)) || !ShotJudge.Serves(m.Current, _playing, OnFrame)))
        {
            _must.Clear();
            _must.AddRange(_strikes);
            _must.AddRange(_playing);
            var yaw = m.Current.Yaw;
            var first = _strikes.Count > 0 ? _strikes : _playing;
            // Watching, to the stop's own shot where it holds them, else to a stop's kind of shot: a cut at 35° from a stop's 14° was
            // a cut up and a descent after.
            Shot? low = null;
            if (composer.Live is null)
            {
                // Seen with room: the bodies about the beat taken as wider than they're drawn (CutClearance), so a source stepping in
                // during the ticks before the strike doesn't hide it again and send a second cut after the first (the bandits' split
                // fight, 6915 and 6918: 15° and again 15° three ticks apart). Where nothing sees it with that room, as before.
                var roomier = finder.Sight.Wider(Tuning.CutClearance);
                low = Camera.Stopped && _stop?.Shot is { } roomy && ShotJudge.Serves(roomy, _must, _shots.Seen(roomier)) ? roomy : null;
                // Chosen for the stop's whole subject where one shot holds it (its results to come gathered over its lifetime), so a result
                // joining a few ticks after the cut is already served: the user's note 3467, a cut at 3139 to a shot that left the bodies of
                // a result known for 400 ticks, found afresh 95° back as it joined at 3153.
                if (low is null && Camera.Stopped && _stop is { Later: > 0 } whole)
                {
                    _mustWhole.Clear();
                    _mustWhole.AddRange(_must);
                    _mustWhole.AddRange(whole.Bodies);
                    low = _shots.FindStop(_mustWhole, yaw, m.Current.Pitch, null, roomier) ?? _shots.FindStop(_mustWhole, yaw, m.Current.Pitch, null, finder.Sight);
                }
                low ??= _shots.FindStop(_must, yaw, m.Current.Pitch, null, roomier);
                low ??= Camera.Stopped && _stop?.Shot is { } kept && ShotJudge.Serves(kept, _must, _shots.Seen(finder.Sight)) ? kept
                    : _shots.FindStop(_must, yaw, m.Current.Pitch, null, finder.Sight);
            }

            if ((low ?? _shots.Find(_must, yaw, _sources, sight: finder.Sight) ?? _shots.Find(_must, yaw, _sources)
                    ?? _shots.Find(first, yaw, _sources, sight: finder.Sight) ?? _shots.Find(first, yaw, _sources)) is { } shot)
            {
                Camera.CutTo(shot);
                BeatCuts++;
                _pin = shot;
                // Watching, the stop goes on from the shot cut to, and the drift with it.
                if (Camera.Stopped && _stop is { } stop)
                    (stop.Shot, _rise, _stopPitch) = (shot, 1, shot.Pitch);
                // A result cut to is held in the shot cut to a whole outcome hold from the cut, whether it strikes now or is already
                // playing: the hold it struck in isn't split across the cut and let go early.
                if (composer.Live is null && (struckNow.Count > 0 || _playing.Count > 0))
                {
                    _hold = (shot, d + composer.Pacing.OutcomeHold);
                    Holds++;
                }
                else
                {
                    _hold = null;
                }
                Camera.Intent.Moved = (_strikes.Count > 0 ? "cut to a beat about to strike" : "cut to hold the beats playing", 0);
            }
        }

        FillIntent();
        var drawn = Camera.Camera;
        return new DrawnCamera(drawn.Position, drawn.Aim, drawn.LookXZ);
    }

    /// <summary>
    /// The bodies walking in the drawing, outside the action led with and the turn the player plays: each held from when it has walked
    /// <see cref="CameraTuning.WalkerLeast"/> from where it set off till <see cref="CameraTuning.WalkerAfter"/> after it stops.
    /// </summary>
    private void FindWalkers(BattleComposer composer, BattleFrame frame, DrawnAction? lead, DrawnAction? live, int d)
    {
        var t = Tuning;
        _walkers.Clear();
        _matters.Clear();
        _closing.Clear();
        foreach (var b in frame.Bodies)
        {
            var c = b.Combatant;
            if (b.Alpha == 0 || (b.Standing & BodyState.Freed) != 0 && (b.Standing & BodyState.Dead) != 0)
            {
                _walks.Remove(c);
                continue;
            }
            if (!_walks.TryGetValue(c, out var w))
            {
                _walks[c] = (b.Centre, b.Centre, int.MinValue / 2, Vector3.Zero);
                continue;
            }
            var step = b.Centre - w.At;
            step.Y = 0;
            if (step.Length() > t.WalkerStep)
            {
                if (d - w.Last > t.WalkerAfter)
                    (w.From, w.Speed) = (w.At, Vector3.Zero);
                w.Last = d;
            }
            // Its speed across the ground, units a drawn tick, evened over its stride (the original's movement moves a body every other tick).
            w.Speed += (step - w.Speed) * MathF.Min(1, 1 / MathF.Max(t.WalkerSmoothing * 60, 1));
            w.At = b.Centre;
            _walks[c] = w;
            // A reserve walking on (Joining) isn't one: it's seen at whatever distance the fight's shot has.
            if (d - w.Last <= t.WalkerAfter && Across(w.At - w.From) >= t.WalkerLeast && c != lead?.Current && c != live?.Current
                && (b.Standing & BodyState.Joining) == 0)
            {
                // Where it is, and where its walk ends, the recording having it, so the camera draws back once rather than chasing it; with
                // that too far, where it will be a moment on, as the camera trails a goal that moves.
                var radius = c.Body.ScaledRadius;
                // Whether it matters: a walk that goes far enough, ending within WalkerMatters of one of the other side (a reserve coming
                // on to fight, an enemy closing on the party). Else it's held only where that's cheap.
                var ends = composer.EpisodeEnd(c);
                var stops = ends ?? b.Centre;
                // Whom it walks for: its own action's target where it has one, as the camera's shot of an AI's walk holds it (the
                // bandits' fight, 2945: a walkers' stop at Brenna, nearest where the walk ended, while the walk was at Sholeh); else
                // the nearest of the other side to where its walk ends.
                var aimed = WalkTarget(composer, c, d);
                var on = aimed is not null && frame.Bodies.Any(o => o.Combatant == aimed && o.Alpha > 0 && (o.Standing & (BodyState.Freed | BodyState.Dead)) == 0
                        && Across(o.Centre - stops) <= t.WalkerMatters)
                    ? aimed
                    : frame.Bodies.Where(o => o.Combatant.Hostile != c.Hostile && o.Alpha > 0
                        && (o.Standing & (BodyState.Freed | BodyState.Dead)) == 0 && Across(o.Centre - stops) <= t.WalkerMatters)
                    .OrderBy(o => Across(o.Centre - stops)).Select(o => o.Combatant).FirstOrDefault();
                var matters = Across(stops - w.From) >= t.WalkerWorth && on is not null;
                var closing = (c, on, d - w.Last <= 2);
                _walkers.Add(new ShotSubject(b.Centre, radius, t.WalkerWeight));
                _matters.Add(matters);
                _closing.Add(closing);
                if (ends is { } end && Across(end - b.Centre) is > 0.5f and var way && way <= t.WalkerEndReach)
                {
                    _walkers.Add(new ShotSubject(end, radius, t.WalkerWeight));
                    _matters.Add(matters);
                    _closing.Add(closing);
                    EndsHeld++;
                }
                else if (d - w.Last <= 2)
                {
                    _walkers.Add(new ShotSubject(b.Centre + w.Speed * (t.WalkerLead * 60), radius, t.WalkerWeight));
                    _matters.Add(matters);
                    _closing.Add(closing);
                }
            }
        }

        static float Across(Vector3 v) => new Vector2(v.X, v.Z).Length();
    }

    /// <summary>The target of the action <paramref name="walker"/> walks in now, as its frame has it (<see cref="SceneFacts.AiTarget"/>), or null.</summary>
    private static Combatant? WalkTarget(BattleComposer composer, Combatant walker, int d)
    {
        var actions = composer.Actions;
        foreach (var a in composer.DrawingNow())
        {
            // An AI's walk only: its shot is the camera's, which holds whom it acts on.
            if (a.Current != walker || !walker.Controlled)
                continue;
            var tick = Math.Clamp(a.TickAt(d), Math.Max(a.First, actions.Kept), actions.Last);
            // While it walks: a body stepping in its action's other states (a stagger, a turn to face) isn't walking for anyone.
            if (actions[tick].Facts is { AiTarget: { } target, Fleeing: false, State: CombatState.Moving })
                return target;
        }
        return null;
    }

    /// <summary>
    /// How many drawn ticks before a beat to come strikes it's held: as long as the aim takes to cross to it at its cap
    /// (<c>2√(d / a)</c>), by <see cref="CameraTuning.PlanSlack"/>, plus <see cref="CameraTuning.PlanMargin"/>, no more than
    /// <see cref="CameraTuning.PlanMost"/>.
    /// </summary>
    private int Ahead(FramedBeat f, Vector3? aim)
    {
        var t = Tuning;
        var way = aim is { } a ? new Vector2(f.Subject.X - a.X, f.Subject.Z - a.Z).Length() : 0;
        return Math.Min(t.PlanMost, t.Crossing(way) + t.PlanMargin);
    }

    /// <summary>
    /// The enhanced camera's goal, holding the beats and the walkers besides (<see cref="EnhancedCamera.Reframe"/>): in an outcome hold, the
    /// shot held; else as it is if it holds them; else drawn back the same way round, aimed where it was, then at the middle of them all;
    /// else the shot holding them all nearest its way round, then the beats with whose turn it is. The walkers are let go before the beats
    /// are. With only beats to come and none about to strike, a goal so far off the shot shown that moving to it would be a cut isn't
    /// taken: the beat's own cut comes as it nears.
    /// </summary>
    /// <summary>
    /// The goal (<see cref="EnhancedCamera.Reframe"/>): the stop's shot, else the director's own framing (<see cref="Frame"/>); and while the
    /// player watches with no stop featured, that shot brought under the stop's rule (<see cref="Lower"/>), its pitch eased at
    /// <see cref="CameraTuning.StopPitchRate"/>, given a move by the same rule and memory as a stop's (<see cref="ChooseMove"/>), and held
    /// as it was where a turn of the player's opens within <see cref="CameraTuning.WatchQuiet"/> (docs/systems/cameras.md, "The watch").
    /// </summary>
    private Shot Reframe(Shot goal, IReadOnlyList<ShotSubject> held)
    {
        var shot = Frame(goal, held);
        if (Camera.Mode == ViewMode.Control && Camera.Motion is { } c)
        {
            (_watchPitch, _watchKey, _wasQuiet) = (null, null, false);
            return Control(shot, c);
        }
        _controlPitch = null;
        if (Camera.Stopped || Camera.Mode != ViewMode.Watch || Camera.Motion is not { } m)
        {
            (_watchPitch, _watchKey, _wasQuiet, _lowered) = (null, null, false, null);
            return shot;
        }
        // A turn of the player's about to open, with its cut: the watch keeps doing what it was doing rather than set off on a turn the
        // cut would cut short (the user's note 738: a wolf's walk began a swing 15 ticks before Alaron's turn cut in).
        if (_quiet)
        {
            // Where the camera comes to rest as the quiet begins: kept, its drift going on over it. (The watch's last shot, kept from an
            // earlier stretch, was a cut away: the bandits' 1543.)
            Framed = _lookingFor > 0 ? (_lookingNow ? "quiet, looking ahead" : "quiet, a turn to open") : "quiet, a turn opening";
            Camera.Move = _shotMove;
            // The director's own shot: B's own cut to its new plan isn't made either (the bandits' 1543).
            Camera.Steady = true;
            if (!_wasQuiet || _quietShot is null)
                _quietShot = m.Moving ? m.Rest : m.Current;
            _wasQuiet = true;
            return _quietShot.Value;
        }
        var quietEnded = _wasQuiet;
        _wasQuiet = false;
        var heldOff = HoldOff(goal, shot, m, quietEnded);
        if (heldOff is { } incumbent)
        {
            shot = incumbent;
            _lowered = null;
        }
        // Not a shot a result is held or braced in, nor the pin: those keep what strikes on the screen, seen.
        else if (_hold is null && _brace is null && _pin is null)
        {
            shot = Lower(shot, held);
            // No nearer than a stop stands: the director's own shots cut to while watching stood at 6 (the recording's 7067, till 7190).
            if (shot.Distance < Tuning.StopLeast)
                shot = shot with { Distance = Tuning.StopLeast };
        }
        else
        {
            _lowered = null;
        }
        var step = ShotFinder.Rad(Tuning.StopPitchRate) / 60;
        var from = _watchPitch ?? m.Current.Pitch;
        _watchPitch = from + Math.Clamp(shot.Pitch - from, -step, step);
        shot = shot with { Pitch = _watchPitch.Value };
        // A move for the shot, chosen as it changes: the lead action and what the enhanced camera makes of it.
        var key = (Lead?.Index ?? -1, Camera.Kind);
        if (_watchKey != key)
        {
            _watchKey = key;
            var walk = Camera.Kind.Contains("walk", StringComparison.Ordinal);
            var melee = held.Count >= 2 && Ground(held[0].At - held[1].At) <= Tuning.WatchMelee;
            _shotMove = ChooseMove(walk ? "walk" : "shot", melee, shot);
        }
        Camera.Move = _shotMove;
        return shot;
    }

    /// <summary>
    /// Foresight before commitment (docs/systems/cameras.md, "The watch", what is already known to come): where B's own shot would become
    /// the goal changed (its kind or shot stepping, or the quiet ending onto it) while a result's stop is already known to begin within
    /// the time the view would take to reach B's new shot plus <see cref="CameraTuning.HoldOffDwell"/>, the goal the camera has is kept,
    /// drifting, till the stop begins and asks its keep-first question of it. Not where it no longer holds the bodies playing now. Null
    /// for B's shot as today.
    /// </summary>
    private Shot? HoldOff(Shot own, Shot shot, CappedMotion m, bool quietEnded)
    {
        var t = Tuning;
        var kind = Camera.Kind;
        var changed = quietEnded || _ownKind != kind || _ownLast is not { } last || !SameShot(last, own);
        (_ownLast, _ownKind) = (own, kind);
        // B's shot as the goal, drawn back for walkers or easing in from that or not.
        var b = Framed is "goal" or "goal holds the beats" or "back, walkers" or "back, easing in";
        if (!b || t.HoldOffDwell <= 0 || Camera.Opening || Camera.Entering || Next is not { } next
            || Camera.Finder is null || _hold is not null || _brace is not null || _pin is not null)
        {
            _heldOff = null;
            return null;
        }
        if (_heldOff is null && !changed)
            return null;
        var keep = _heldOff ?? Camera.Planned;
        // The bodies playing now are in the shot kept: the user never watches an empty shot while something happens off it.
        if (_playing.Count > 0 && !ShotJudge.Serves(keep, _playing, Seen))
        {
            _heldOff = null;
            return null;
        }
        if (_heldOff is null)
        {
            // B's new shot already showing the stop to come is set off toward: the camera goes there anyway.
            if (ShotJudge.Serves(shot, next.Stop.Bodies, Seen))
                return null;
            // Nor a change too small to set off on: the stop's own move from there is no greater.
            if (MathF.Abs(Shot.Wrap(shot.Yaw - keep.Yaw)) <= ShotFinder.Rad(t.HoldOffTurn) && Ground(shot.Aim - keep.Aim) <= t.HoldOffAim)
                return null;
            var now = m.Current;
            var turn = MathF.Max(now.Pitch, shot.Pitch) < ShotFinder.Rad(75) ? MathF.Abs(Shot.Wrap(shot.Yaw - now.Yaw)) : 0;
            var reach = Math.Max(t.Flight(Ground(shot.Aim - now.Aim)), (int)MathF.Ceiling(BeatShots.TurnTime(turn, t) * 60));
            if (next.In > reach + t.HoldOffDwell || next.In <= 2)
                return null;
            // Kept till the stop begins, so long as it is still known to come by then: a stop a tick later is no reason to let go.
            _heldOffUntil = _drawn + next.In + t.HoldOffDwell;
            HeldOff++;
        }
        else if (_drawn > _heldOffUntil)
        {
            _heldOff = null;
            return null;
        }
        HeldOffTicks++;
        _heldOff = keep;
        Framed = "held off, a stop to come";
        Camera.Steady = true;
        Camera.HeldOff = true;
        return keep;
    }

    /// <summary>
    /// Whether the drift keeps <paramref name="bodies"/> in <paramref name="shot"/>: on a goal held off for a stop to come, only what the
    /// shot planned holds can be lost; elsewhere, as before, every body (judged everywhere, it drifted walkers out of B's shots in the
    /// split fights: the walk's distance reversed 8 to 11, the eye lifted 417 to 519 ticks; on the quiet's shot too, still 11). A goal kept
    /// that never held them (the quiet's shot or one held off, with a far reserve walking in) was blocked both ways round by them, and
    /// the view stood at about 1° in two seconds (tape 093806, 8646–8760).
    /// </summary>
    private bool DriftKeeps(Shot shot, List<ShotSubject> bodies) =>
        bodies.Count == 0 || ShotJudge.Serves(shot, bodies, Seen)
        || Camera.HeldOff && !ShotJudge.Serves(Camera.Planned, bodies, Seen);

    private Shot? _heldOff, _ownLast;
    private int _heldOffUntil;
    private string? _ownKind;

    /// <summary>Times B's changed shot was held off for a stop known to come, and the ticks it was held off.</summary>
    public int HeldOff { get; private set; }

    public int HeldOffTicks { get; private set; }

    private int _strikeIn;

    /// <summary>Watching ticks a cut for a beat about to strike was spared, the move under way having it on the screen as it strikes.</summary>
    public int CutsSpared { get; private set; }

    /// <summary>The shot <paramref name="ticks"/> on, the capped motion stepped toward the goal as it stands: where the move under way has the camera then.</summary>
    private Shot Ahead(CappedMotion m, int ticks) => m.Predict(Camera.Goal, ticks);


    /// <summary>For the harness: how far the camera was from the stop's shot when the watch's cut was weighed.</summary>
    public string ArrivingWhy { get; private set; } = "";

    /// <summary>
    /// In a turn the player plays: the shot over the shoulder no lower than <see cref="CameraTuning.ShoulderLeast"/> (it fell to 6° as
    /// Brenna walked, the user's note 2857), and the director's own shots (a result's hold, brace, pin or one of its own, which stood at
    /// 35° and rose there at 109°/s, 9345) eased in pitch at <see cref="CameraTuning.ControlPitchRate"/>; B's own turn's shot, which it
    /// cuts to as the turn opens, is left to B.
    /// </summary>
    private Shot Control(Shot shot, CappedMotion m)
    {
        var t = Tuning;
        if (Camera.Kind.StartsWith("over the shoulder", StringComparison.Ordinal) && shot.Pitch < ShotFinder.Rad(t.ShoulderLeast))
            shot = shot with { Pitch = ShotFinder.Rad(t.ShoulderLeast) };
        if (Camera.Kind.StartsWith("over the shoulder", StringComparison.Ordinal))
            shot = Shoulder(shot);
        if (Framed == "goal")
        {
            _controlPitch = null;
            return shot;
        }
        var step = ShotFinder.Rad(t.ControlPitchRate) / 60;
        var from = _controlPitch ?? m.Current.Pitch;
        _controlPitch = from + Math.Clamp(shot.Pitch - from, -step, step);
        return shot with { Pitch = _controlPitch.Value };
    }


    private float? _controlPitch;

    /// <summary>
    /// The shot over the shoulder in a turn the player plays, answering what it looks at (the user's 2857: "What is it even trying to look
    /// at right now?", and 738, Alaron shown from the front as his turn opened):
    /// - standing, the pack or target it's named for within <see cref="CameraTuning.ShoulderPackWithin"/> of the frame's half-width: turned
    ///   toward it about the aim, by the least that brings it in with the character still held, at most <see cref="CameraTuning.ShoulderPackTurn"/>;
    ///   where none does, the shot stays on the character as it is.
    /// </summary>
    private Shot Shoulder(Shot shot)
    {
        var t = Tuning;
        var lens = t.Lens;
        // The turn toward the pack is kept as the character walks on, so a walk set off from a stand doesn't swing the view back to the
        // shoulder's own way and the next stand round to the pack again (the user's note 921, Nov 26: 18° there and back as Alaron set
        // off and stopped); only a new target, or a turn of the player's own steering, takes another.
        if (Camera.Target != _packTurnOf)
            (_packTurn, _packTurnOf) = (0, Camera.Target);
        var still = Camera.FollowSpeed is not { } v || new Vector2(v.X, v.Z).Length() < 0.3f;
        var kept = shot with { Yaw = Shot.Wrap(shot.Yaw + _packTurn) };
        if (!still || Camera.ShoulderPack is not { } pack || !Camera.Kind.Contains("pack", StringComparison.Ordinal) || Camera.FollowAt is not { } me)
        {
            if (_packTurn != 0)
                Framed = "turned toward its pack";
            return kept;
        }
        var (x, _, depth) = ShotFraming.OnScreen(kept, pack, lens);
        if (depth > 0 && MathF.Abs(x) <= t.ShoulderPackWithin)
        {
            if (_packTurn != 0)
                Framed = "turned toward its pack";
            return kept;
        }
        // Toward the side the pack is on: positive x is the screen's right, which a turn of the yaw the other way brings in.
        var way = depth > 0 ? -MathF.Sign(x) : MathF.Sign(Shot.Wrap(MathF.Atan2(shot.Aim.X - pack.X, shot.Aim.Z - pack.Z) - shot.Yaw));
        for (var dy = 3f; dy <= t.ShoulderPackTurn; dy += 3)
        {
            var turned = shot with { Yaw = Shot.Wrap(shot.Yaw + way * ShotFinder.Rad(dy)) };
            var (tx, _, td) = ShotFraming.OnScreen(turned, pack, lens);
            if (td > 0 && MathF.Abs(tx) <= t.ShoulderPackWithin && ShotFraming.Holds(turned, new ShotSubject(me), lens))
            {
                Framed = "turned toward its pack";
                _packTurn = way * ShotFinder.Rad(dy);
                return turned;
            }
        }
        return kept;
    }

    /// <summary>The turn toward its pack the shot over the shoulder keeps (<see cref="Shoulder"/>), and the target it was taken for.</summary>
    private float _packTurn;
    private Combatant? _packTurnOf;

    private float? _watchPitch;
    private (int, string)? _watchKey;
    private WatchMove? _shotMove;
    private bool _quiet;
    private int _lookingFor;
    private bool _lookingNow;
    private bool _wasQuiet;
    private Shot? _quietShot;

    /// <summary>
    /// Whether the watch sets off on nothing new but a result: the run-ahead still looking (<see cref="BattleComposer.Looking"/>, for
    /// <see cref="CameraTuning.LookingMost"/> at most), or a turn of the player's about to open (<see cref="CameraTuning.WatchQuiet"/>).
    /// </summary>
    public bool Quiet => _quiet;

    /// <summary>
    /// The director's own watched shot under the stop's rule: no higher than 22° nor farther than <see cref="CameraTuning.StopFar"/>
    /// where the same way round, aimed where it was, at 14°, 18° or 22° holds and sees what it held and the beats; else as it is.
    /// </summary>
    private Shot Lower(Shot shot, IReadOnlyList<ShotSubject> held)
    {
        var t = Tuning;
        var within = shot.Pitch <= ShotFinder.Rad(22.5f) && shot.Distance <= t.StopFar;
        if (Camera.Finder is not { } finder)
            return shot;
        // The framing is chosen once for the lead action and kept while it serves (the user's note 2139: a walk's distance went 12.4,
        // 10.0, 8.8, 10.5, 7.9 in 150 ticks, the pan with the walker and a lower shot of the held swapped each time B's eased pitch
        // crossed 22.5°). The incumbent is asked first; a threshold crossed mid-walk doesn't swap one framing for the other.
        var lead = Lead?.Index ?? -1;
        if (_lowered is { } k && k.Lead != lead)
            _lowered = null;
        _all.Clear();
        _all.AddRange(held);
        _all.AddRange(_extra);
        var walk = held.Count > 0 && Camera.Kind.Contains("walk", StringComparison.Ordinal);
        if (_lowered is { Choice: 1 } lowKept && LowAt(lowKept.Pitch) is { } keptLow)
            return keptLow;
        if (_lowered is { Choice: 2 } && walk && PanWith() is { } keptPan)
            return keptPan;
        if (within)
        {
            _lowered = (lead, 0, 0);
            return shot;
        }
        foreach (var p in (float[])[14, 18, 22])
        {
            var pitch = ShotFinder.Rad(p);
            if (pitch > shot.Pitch)
                break;
            if (LowAt(pitch) is { } low)
            {
                _lowered = (lead, 1, pitch);
                return low;
            }
        }
        // A walk too long for one near shot (a reserve coming on from the field's edge, held with where it ends at 40 to 58): a pan with
        // the walker instead, aimed at it at a stop's height and reach, the way round kept; B's own cut to its wide shot isn't made.
        if (walk && PanWith() is { } pan)
        {
            _lowered = (lead, 2, 0);
            return pan;
        }
        _lowered = (lead, 0, 0);
        return shot;

        Shot? LowAt(float pitch)
        {
            var low = shot with { Pitch = pitch, Distance = MathF.Max(t.MinDistance, ShotFraming.DistanceToHold(_all, shot.Aim, shot.Yaw, pitch, t.Lens)) };
            // Seen past the bodies too: low, one stands in front of another more often.
            return low.Distance <= t.StopFar && ShotJudge.Serves(low, _all, _shots.Seen(finder.Sight)) && ShotJudge.Serves(low, _all, Seen) ? low : null;
        }

        Shot? PanWith()
        {
            var walker = held[0];
            var pitch = ShotFinder.Rad(t.StopPitch);
            var pan = shot with { Aim = walker.At, Pitch = pitch, Distance = MathF.Max(t.StopLeast, ShotFraming.DistanceToHold([walker], walker.At, shot.Yaw, pitch, t.Lens)) };
            if (pan.Distance > t.StopFar || !ShotJudge.Serves(pan, [walker], _shots.Seen(finder.Sight)))
                return null;
            Framed = "pan with the walker";
            Camera.Steady = true;
            Camera.TravelCap = t.TravelAcceleration;
            return pan;
        }
    }

    /// <summary>The framing <see cref="Lower"/> chose for the lead action: 0 B's shot as it is, 1 lowered to the pitch kept, 2 the pan with the walker.</summary>
    private (int Lead, int Choice, float Pitch)? _lowered;

    /// <summary>The director's own framing of B's goal: the hold, the brace, the pin, a shot of its own, the draw-backs.</summary>
    private Shot Frame(Shot goal, IReadOnlyList<ShotSubject> held)
    {
        // The watch: the stop's shot, which the beats' and walkers' framing below doesn't touch.
        Framed = "goal";
        if (Camera.Stopped && _stop is { } stop)
            return StopShot(goal, stop);
        // The outcome hold: the shot the result struck in, drawn back where that holds the walkers too.
        if (_brace is { } brace)
        {
            Framed = "brace";
            return brace;
        }
        if (_hold is { } hold)
        {
            Framed = "hold";
            return _walkers.Count == 0 || Camera.Finder is null ? hold.Shot : WithWalkers(hold.Shot, _playing);
        }
        // A draw-back is the goal's it was taken over: a goal of another shot (a beat's cut, a result, a new plan) or a turn of the
        // player's opening is never widened by it. In the player's turn the goal is the character's one shot throughout, however it
        // turns and stands; while watching, a goal not the same shot (SameShot) is another.
        // A turn's opening lets it go whatever the goal: easing in from a draw-back taken over the shot before, the cut to the turn's
        // own shot, the same shot near enough, landed widened (the bandits' 1766).
        // Its first opening only: a turn come back to from a menu, an aim or a hold keeps its draw-back.
        _opening = Camera.Entering && Camera.Opened is { First: true };
        if (_opening || Camera.Watched && _backGoal is { } was && !SameShot(was, goal))
            _back = null;
        _backGoal = goal;
        if (_extra.Count == 0 && _walkers.Count == 0 || Camera.Finder is not { } finder)
        {
            // A draw-back for walkers is kept WalkerKeep once taken, then eased in at ZoomInTime's pace, so it never pumps.
            if (_back is { } wide && _extra.Count == 0 && wide > goal.Distance * 1.02f)
            {
                if (_drawn - _backSince >= Tuning.WalkerKeep)
                    wide = goal.Distance + (wide - goal.Distance) * MathF.Exp(-1f / 60 / MathF.Max(Tuning.ZoomInTime, 1e-3f));
                _back = wide;
                Framed = "back, easing in";
                return goal with { Distance = wide };
            }
            _back = null;
            return goal;
        }
        // A shot cut to for the beats, kept while it holds them: so they play out in one steady shot. And a shot of its own, likewise.
        // Either is the director's, already shown or being moved to: the camera's own cut to a new shot of its own isn't made to it.
        if (_pin is { } pin)
        {
            if (ShotJudge.Serves(pin, _extra, Seen))
            {
                Framed = "pin";
                Camera.Steady = true;
                return Kept(pin);
            }
            _pin = null;
        }
        if (_own is { } own)
        {
            // While the camera is still on its way to it, it's kept so long as it holds what strikes or plays: a beat only coming that
            // it doesn't hold waits for it to arrive, where a new shot of its own for it sent a camera turning hard back the way it came.
            if (_extra.Count > 0 && (ShotJudge.Serves(own, _extra, Seen)
                || Camera.Motion is { Moving: true } && ShotJudge.Serves(own, _strikes, Seen) && ShotJudge.Serves(own, _playing, Seen)))
            {
                Framed = "own kept";
                Camera.Steady = true;
                return Kept(own);
            }
            _own = null;
        }
        // Only walkers besides: the goal as it is, drawn back to hold each it can, and no nearer again while any still walks.
        if (_extra.Count == 0)
            return Back(goal, held);
        _back = null;
        var found = Hold(goal, held, _walkers.Count > 0) ?? (_walkers.Count > 0 && _extra.Count > 0 ? Hold(goal, held, false) : null);
        if (found is { } shot)
            return shot;
        // The shot shown, or the one it's headed for, holding the beats: kept, rather than a shot of its own taken away from it.
        if (Camera.Motion is { } m)
        {
            var headed = m.Moving ? m.Rest : m.Current;
            if (ShotJudge.Serves(headed, _extra, Seen))
            {
                Framed = "shown holds the beats";
                return headed;
            }
        }
        return _extra.Count > 0 ? Own(goal, held, finder) : goal;

        Shot Kept(Shot shot) => _walkers.Count == 0 ? shot : WithWalkers(shot, _extra);
    }

    /// <summary>
    /// The goal with only walkers to hold besides: drawn back the same way round, aimed where it was, as far as holds each walker that
    /// one shot no farther than <see cref="CameraTuning.BeatDistance"/> can hold and see, and kept at least that far while any still
    /// walks. So the view widens once for them and stays, where it had gone between the goal, a shot drawn back and one aimed at the
    /// middle of them all as each walker came into reach, was hidden or stopped: the user's wobble as the bandits walked in Alaron's
    /// turn (Nov 11). It comes in again, under the caps, once none walks.
    /// </summary>
    private Shot Back(Shot goal, IReadOnlyList<ShotSubject> held)
    {
        // A turn of the player's opens on its own shot, its cut never widened: walkers still walking draw it back from there.
        // The walkers its draw-back was let go over aren't drawn back for again within BackRetake: let go and taken again over the same
        // walkers, the view closed in and opened out within a second (the bandits' 9265: 14 to 8.7 as Sholeh's turn opened, 9.4 after).
        if (_opening)
        {
            _letGo.Clear();
            foreach (var (who, _, _) in _closing)
                _letGo.Add(who);
            _letGoAt = _drawn;
            Framed = "goal";
            return goal;
        }
        var t = Tuning;
        var finder = Camera.Finder!;
        var distance = goal.Distance;
        for (var i = 0; i < _walkers.Count; i++)
        {
            if (_drawn - _letGoAt <= BackRetake && _letGo.Contains(_closing[i].Who))
                continue;
            var w = _walkers[i];
            _all.Clear();
            _all.AddRange(held);
            _all.Add(w);
            var back = goal with { Distance = MathF.Max(goal.Distance, ShotFraming.DistanceToHold(_all, goal.Aim, goal.Yaw, goal.Pitch, t.Lens)) };
            _all.RemoveRange(0, _all.Count - 1);
            // Held where it matters (WalkerMatters), up to WalkerMost; else only where that's cheap (WalkerCheap).
            var most = goal.Distance * (_matters[i] ? t.WalkerMost : t.WalkerCheap);
            if (back.Distance <= MathF.Min(t.BeatDistance, most) && ShotJudge.Serves(back, _all, _shots.Seen(finder.Sight)))
                distance = MathF.Max(distance, back.Distance);
        }
        if (distance > (_back ?? goal.Distance) * 1.02f)
        {
            Moved("drawn back to hold the walkers");
            if (_back is null || _back <= goal.Distance * 1.02f)
                _backSince = _drawn;
        }
        // No nearer again while any still walks, the shot's own distance among it.
        _back = MathF.Max(distance, _back ?? 0);
        if (_back is not { } drawn || drawn <= goal.Distance * 1.001f)
        {
            Framed = "goal";
            return goal;
        }
        Framed = "back, walkers";
        Widened++;
        return goal with { Distance = drawn };
    }

    /// <summary>
    /// Whether <paramref name="next"/> is the same shot as <paramref name="was"/>, a tick on: no more than
    /// <see cref="CameraTuning.BackSameTurn"/> round, and its distance and aim moved by no more than a quarter of the distance.
    /// </summary>
    private bool SameShot(Shot was, Shot next) =>
        MathF.Abs(Shot.Wrap(next.Yaw - was.Yaw)) <= ShotFinder.Rad(Tuning.BackSameTurn)
        && MathF.Abs(next.Distance - was.Distance) <= was.Distance * 0.25f
        && Vector3.Distance(next.Aim, was.Aim) <= MathF.Max(1, was.Distance * 0.25f);

    /// <summary>
    /// <paramref name="shot"/> drawn back the same way round, aimed where it is, to hold the walkers besides <paramref name="must"/>, if
    /// that's near enough and sees them all; else as it is.
    /// </summary>
    private Shot WithWalkers(Shot shot, List<ShotSubject> must)
    {
        if (ShotJudge.Serves(shot, _walkers, Seen))
            return shot;
        _all.Clear();
        _all.AddRange(must);
        _all.AddRange(_walkers);
        var back = shot with { Distance = MathF.Max(shot.Distance, ShotFraming.DistanceToHold(_all, shot.Aim, shot.Yaw, shot.Pitch, Tuning.Lens)) };
        return back.Distance <= Tuning.BeatDistance && ShotJudge.Serves(back, _all, _shots.Seen(Camera.Finder!.Sight)) ? back : shot;
    }

    /// <summary>
    /// The goal holding what it must (the beats, and the walkers if <paramref name="walkers"/>): as it is; drawn back the same way round,
    /// aimed where it was; or aimed at the middle of them all. Null if none of those does.
    /// </summary>
    private Shot? Hold(Shot goal, IReadOnlyList<ShotSubject> held, bool walkers)
    {
        var t = Tuning;
        var finder = Camera.Finder!;
        _all.Clear();
        _all.AddRange(_extra);
        if (walkers)
            _all.AddRange(_walkers);
        if (_all.Count == 0)
            return goal;
        if (ShotJudge.Serves(goal, _all, Seen))
        {
            Framed = walkers ? "goal holds all" : "goal holds the beats";
            return goal;
        }
        var must = _all.Count;
        _all.AddRange(held);
        var back = goal with { Distance = MathF.Max(goal.Distance, ShotFraming.DistanceToHold(_all, goal.Aim, goal.Yaw, goal.Pitch, t.Lens)) };
        if (back.Distance <= t.BeatDistance && ShotJudge.Serves(back, _all, _shots.Seen(finder.Sight)) && Reachable(back))
        {
            Framed = walkers ? "back, all" : "back, beats";
            Widened++;
            Moved(walkers ? "drawn back to hold the beats and walkers" : "drawn back to hold the beats");
            return back;
        }
        var middle = finder.Framed(_all, goal.Yaw, goal.Pitch, t.BeatDistance);
        if (ShotJudge.Serves(middle, _all, _shots.Seen(finder.Sight)) && Reachable(middle))
        {
            Framed = walkers ? "middle, all" : "middle, beats";
            Widened++;
            Moved(walkers ? "drawn back to hold the beats and walkers" : "drawn back to hold the beats");
            return middle;
        }
        _all.RemoveRange(must, _all.Count - must);
        Framed = back.Distance > t.BeatDistance ? $"too far ({back.Distance:F0})" : !ShotJudge.Serves(back, _all, _shots.Seen(finder.Sight)) ? "hidden" : "unreachable";
        return null;
    }

    /// <summary>A shot of its own holding the beats, nearest the goal's way round, kept while it holds them (<see cref="_own"/>).</summary>
    private Shot Own(Shot goal, IReadOnlyList<ShotSubject> held, ShotFinder finder)
    {
        _all.Clear();
        _all.AddRange(held);
        _all.AddRange(_extra);
        _must.Clear();
        _must.AddRange(_extra);
        if (held.Count > 0)
            _must.Add(held[0]);
        // Nearest the way round the camera is headed, so a camera still turning isn't sent back the way it came.
        var yaw = Camera.Motion is { Moving: true } m ? m.Rest.Yaw : goal.Yaw;
        // A stop's kind of shot first, low and near (BeatShots.FindStop): the beats' 30° stood the player's own result at 35° (9345).
        var pitchNow = Camera.Motion?.Current.Pitch ?? ShotFinder.Rad(Tuning.StopPitch);
        if (((!Camera.Watched ? _shots.FindStop(_all, yaw, pitchNow, null, finder.Sight) : null) ?? _shots.Find(_all, yaw, _sources, sight: finder.Sight) ?? _shots.Find(_must, yaw, _sources, sight: finder.Sight)
                ?? _shots.Find(_extra, yaw, _sources, sight: finder.Sight) ?? _shots.Find(_extra, yaw, _sources)) is { } group
            && Reachable(group))
        {
            Regrouped++;
            Framed = "own";
            _own = group;
            Moved("a shot of its own to hold the beats");
            return group;
        }
        return goal;
    }

    /// <summary>
    /// Whether the camera may go to <paramref name="shot"/> for the beats held: always if one strikes within
    /// <see cref="CameraTuning.BeatCutAhead"/> or plays; with only beats to come, if moving there from the shot shown wouldn't be a cut.
    /// </summary>
    private bool Reachable(Shot shot)
    {
        if (_strikes.Count > 0 || _playing.Count > 0 || Camera.Motion is not { } m)
            return true;
        var t = Tuning;
        var now = m.Current;
        var turn = MathF.Max(now.Pitch, shot.Pitch) < ShotFinder.Rad(75) ? MathF.Abs(Shot.Wrap(shot.Yaw - now.Yaw)) : 0;
        return Vector3.Distance(shot.Aim, now.Aim) <= t.CutDistance && turn <= ShotFinder.Rad(t.CutTurn)
            && MathF.Abs(shot.Pitch - now.Pitch) <= ShotFinder.Rad(t.CutPitch);
    }

    /// <summary>
    /// A stop of the watch (docs/systems/cameras.md, "The watch"): what one shot features in turn while the player only watches, results
    /// that share a stop (<see cref="BeatShots.SharesStop"/>), or the walkers that matter heading in.
    /// </summary>
    public sealed class WatchStop
    {
        /// <summary>"result", "both" (two stops with no time between, held in one) or "walkers".</summary>
        public required string Kind { get; init; }

        /// <summary>The first beat it features, which names it; null for walkers.</summary>
        public Beat? Key { get; init; }

        /// <summary>The drawn tick its first result strikes, and its last.</summary>
        public int First { get; set; }

        public int Last { get; set; }

        /// <summary>The bodies it holds: each result's subject and source, or the walkers where they are and where they end.</summary>
        public List<ShotSubject> Bodies { get; } = [];

        /// <summary>Who the bodies are, for the camera log.</summary>
        public List<string> Names { get; } = [];

        /// <summary>Where it aims.</summary>
        public Vector3 Mark { get; set; }

        /// <summary>Its shot, found once as it begins and kept while it lasts; null if none holds it.</summary>
        public Shot? Shot { get; set; }

        /// <summary>How far the camera stood as it began.</summary>
        public float From { get; set; }

        /// <summary>What the watch does at it (<see cref="BattleDirector.ChooseMove"/>).</summary>
        public WatchMove? Move { get; set; }

        /// <summary>Whether it kept the shot and the move of the stop before, at the same place (<see cref="BattleDirector.KeptInPlace"/>).</summary>
        public bool Kept { get; set; }

        /// <summary>Whether it took the incumbent exactly as it was, aim included (<see cref="BattleDirector.KeptFirst"/>): its aim doesn't ease to the mark.</summary>
        public bool KeptFirst { get; set; }

        /// <summary>How far its mark lay from the aim shown as it began, on the ground.</summary>
        public float Away { get; set; }

        /// <summary>
        /// The results gathered into its subject from beyond the planning window (<see cref="CameraTuning.PlanMost"/>): already scheduled,
        /// they will fall within this stop, so its shot is chosen for them too.
        /// </summary>
        public int Later { get; set; }

        /// <summary>The results gathered as it began (<see cref="Later"/>): one scheduled after is answered as it joins, as before.</summary>
        public HashSet<Beat> Gathered { get; } = [];

        /// <summary>Whether no shot within the stop's rule held its whole subject as it began, so it took the shot for what strikes first and gathers no later results.</summary>
        public bool Narrow { get; set; }
    }

    /// <summary>Results grouped as one stop would hold them, ordered by when they strike.</summary>
    private sealed class StopGroup(FramedBeat lead, int at)
    {
        public FramedBeat Lead { get; } = lead;

        public int First { get; } = at;

        public int Last { get; set; } = at;

        public List<FramedBeat> Beats { get; } = [lead];
    }

    private WatchStop? _stop;
    private DrawnAction? _staged, _stopLead;
    private readonly List<(FramedBeat Beat, int At)> _items = [], _later = [];
    private readonly List<StopGroup> _groups = [];
    private readonly FollowPoint _mark = new();
    private float _rise = 1;
    private float? _stopPitch;

    /// <summary>The stop the watch features this tick, or null.</summary>
    public WatchStop? Stop => Camera.Stopped ? _stop : null;

    /// <summary>The stop after it, and the drawn ticks till the camera sets off for it, if one is due within the horizon.</summary>
    public (WatchStop Stop, int In)? Next { get; private set; }

    /// <summary>Whether the camera is flying between stops this tick, and the rise its goal is stood back by.</summary>
    public bool Travelling { get; private set; }

    public float Rise => _rise;

    /// <summary>
    /// The watch's stop this tick: the result striking or held (its outcome hold not over) and the results sharing its stop; else the
    /// next, once the camera must set off to arrive <see cref="CameraTuning.WatchArrive"/> before it strikes; else the walkers that matter;
    /// else none, and the lead action's own shot is what it features. The stop goes on to the next only once its own hold is over, unless
    /// there's no time to fly between them, nor to arrive within <see cref="CameraTuning.WatchLate"/>, where it holds both if one shot can.
    /// False for no stop.
    /// </summary>
    private bool PlanStop(BattleComposer composer, BattleFrame frame, int d)
    {
        var t = Tuning;
        var hold = composer.Pacing.OutcomeHold;
        Travelling = false;
        _items.Clear();
        foreach (var f in composer.PlayingNow())
        {
            var since = f.Tick - f.Beat.From;
            if (since < hold)
                _items.Add((f, d - since));
        }
        foreach (var (f, n) in composer.Coming(t.PlanMost))
        {
            // The action led with, while the camera stages it (an AI's walk, a loosing), comes to its own result as it always has.
            // One the stop featured is named by stays, whatever is staged since.
            if (f.Beat.Action != _staged || n <= t.BeatCutAhead || _stop?.Key == f.Beat)
                _items.Add((f, d + n));
        }
        _items.Sort((a, b) => a.At.CompareTo(b.At));
        // What is scheduled beyond the planning window, out to the stop's own span: which results belong to a stop looks this far,
        // though which beats are near enough to act on stays within PlanMost.
        _later.Clear();
        foreach (var (f, n) in composer.Coming(t.StopLifeMost))
        {
            if (n > t.PlanMost && (f.Beat.Action != _staged || _stop?.Key == f.Beat))
                _later.Add((f, d + n));
        }
        _later.Sort((a, b) => a.At.CompareTo(b.At));
        _groups.Clear();
        foreach (var (f, at) in _items)
        {
            if (_groups.Count > 0 && BeatShots.SharesStop(_groups[^1].Lead, f, t))
            {
                _groups[^1].Beats.Add(f);
                _groups[^1].Last = at;
            }
            else
            {
                _groups.Add(new StopGroup(f, at));
            }
        }
        var aim = Camera.Motion?.Current.Aim ?? Vector3.Zero;
        var cur = _groups.Count > 0 && _groups[0].First <= d ? _groups[0] : null;
        var next = cur is null ? _groups.FirstOrDefault() : _groups.ElementAtOrDefault(1);
        var feature = cur;
        StopGroup? both = null;
        Next = null;
        if (next is not null)
        {
            // The flight, or the pitch's ease down to a stop's height from a higher shot, whichever is longer: a stop set off for 37 ticks
            // before its strike from 30° was still above the target's sight line as it struck, and cut (the wolves' fight).
            var pitchFrom = Camera.Motion?.Current.Pitch ?? 0;
            var easing = (int)(MathF.Max(0, pitchFrom - ShotFinder.Rad(t.StopPitch)) / ShotFinder.Rad(MathF.Max(t.StopPitchRate, 1e-3f)) * 60);
            var cross = Math.Max(t.Flight(Ground(BeatShots.Middle(next.Lead) - aim)), easing);
            var due = next.First - t.WatchArrive - cross;
            if (cur is null)
            {
                // Once set off for, it's featured till it strikes: the crossing shortens as the camera nears, and due again each tick
                // by what's left of it, a stop arrived at early was let go for a tick and found afresh a few degrees round (the
                // bandits' split battle: the view turned at 24 degrees a second for a moment, half a second before the strike).
                if (d >= due || _stop is { Kind: "result" } going && going.Key == next.Lead.Beat)
                    feature = next;
            }
            else if (d >= due && cur.Last + hold + cross > next.First + t.WatchLate)
            {
                // No time to fly between them, nor to arrive late: one stop for both, aimed at the middle of them all, if one shot holds it.
                both = next;
            }
            if (feature != next)
                Next = (Describe(next, "result"), Math.Max(0, due - d));
        }
        if (feature is not null)
        {
            var kind = both is null ? "result" : "both";
            var begins = _stop is not { } was || was.Kind != kind || was.Key != feature.Lead.Beat;
            var stop = Whole(feature, kind, both, !begins && _stop!.Narrow ? null : both ?? feature, begins ? null : _stop!.Gathered);
            if (begins)
            {
                // The subject gathered over the stop's lifetime first: the incumbent as it is, the shot where the camera looks, or one found,
                // that holds every result already scheduled to fall within it. Where none within the stop's rule does, the shot for what
                // strikes first, as before, and the later results are answered as they join.
                if (stop.Later > 0)
                {
                    if (KeptFirst(stop, Incumbent(), d) || KeptInPlace(stop, tally: false))
                        return true;
                    stop.Shot = FindStop(stop.Bodies, ticks: stop.First - d, inDepth: true);
                    if (stop.Shot is not null)
                    {
                        StopsFound++;
                        return Keep(stop);
                    }
                    LifetimeUnserved++;
                    stop = Whole(feature, kind, both, null, null);
                    stop.Narrow = true;
                }
                // The incumbent first, exactly as it is (KeptFirst); else where the camera already looks: the shot and the move it has, the
                // aim easing softly to the new mark.
                if (KeptFirst(stop, Incumbent(), d) || KeptInPlace(stop))
                    return true;
                stop.Shot = FindStop(stop.Bodies, ticks: stop.First - d, inDepth: true);
                if (stop.Shot is null && both is not null)
                {
                    stop = Describe(feature, "result");
                    stop.Narrow = true;
                    stop.Shot = FindStop(stop.Bodies, ticks: stop.First - d, inDepth: true);
                }
                return Keep(stop);
            }
            var same = _stop!;
            // Results joining the stop it features: its shot found again only if it doesn't hold them.
            if (stop.Bodies.Count != same.Bodies.Count)
            {
                same.Bodies.Clear();
                same.Bodies.AddRange(stop.Bodies);
                same.Names.Clear();
                same.Names.AddRange(stop.Names);
                same.Last = stop.Last;
                same.Mark = stop.Mark;
                same.Later = stop.Later;
                same.Gathered.Clear();
                same.Gathered.UnionWith(stop.Gathered);
                Joins++;
                // The shot it has first, where it keeps the bodies joined too (KeptFirst): kept as it is, a kept-in-place shot's aim
                // still easing to the mark as below.
                if (same.Shot is { } has && Serving(same, has, d))
                    KeptFirstCount++;
                else if (same.Shot is { } kept && Camera.Finder is { } f && !ShotJudge.Serves(kept, same.Bodies, _shots.Seen(f.Sight)))
                {
                    // Widened where the drift has it first: the same way round, aimed at the middle of them all, as far as holds them.
                    // Found again on the finder's steps of yaw, it could land a step round, and the view turned at 24° a second for a
                    // moment as it arrived (the bandits' split battle, Nov 22). Else found from the kept shot's yaw.
                    var yaw = Shot.Wrap(kept.Yaw + Camera.DriftAngle);
                    var wide = kept with
                    {
                        Yaw = yaw,
                        Aim = stop.Mark,
                        Distance = StopDistance(same.Bodies, stop.Mark, yaw, kept.Pitch),
                    };
                    var widens = wide.Distance <= t.StopFar && ShotJudge.Serves(wide, same.Bodies, _shots.Seen(f.Sight));
                    if (!widens)
                        JoinsRefound++;
                    same.Shot = widens
                        ? wide : FindStop(same.Bodies, Camera.Motion is { Moving: true } headed ? headed.Rest.Yaw : kept.Yaw, same.First - d, inDepth: true) ?? kept;
                }
            }
            if (same.Kept && !same.KeptFirst && same.Shot is { } easing)
            {
                _keptMark.Step(same.Mark, t.StopKeepFollow);
                same.Shot = easing with { Aim = _keptMark.At };
            }
            return same.Shot is not null;
        }
        // The walkers closing on someone and whom they close on, as one group (the user's note 6107, Nov 23: "we could have maybe
        // included Abrecan in the camera's follow target, then smoothed the average target"): every walker that matters, every other
        // still moving toward one of the same bodies, and those bodies; its mark the middle of them all drawn WalkedAtPull toward the
        // bodies walked at, smoothed.
        var walkers = new WatchStop { Kind = "walkers" };
        if (WalkersGroup(frame, walkers))
        {
            if (_stop is { Kind: "walkers" } going && going.Shot is { } shot)
            {
                _mark.Step(walkers.Mark, t.StopFollow);
                going.Bodies.Clear();
                going.Bodies.AddRange(walkers.Bodies);
                going.Names.Clear();
                going.Names.AddRange(walkers.Names);
                going.Mark = _mark.At;
                // No nearer than it stood, and farther only as holding them all needs, within StopFar.
                var need = MathF.Min(t.StopFar, StopDistance(going.Bodies, _mark.At, shot.Yaw, shot.Pitch));
                going.Shot = shot with { Aim = _mark.At, Distance = MathF.Max(shot.Distance, need) };
                return true;
            }
            // Quiet, no new walkers' stop: they may be nothing next to what the run-ahead is still looking for.
            if (_quiet)
                return false;
            walkers.Shot = FindStop(walkers.Bodies);
            // Where they can't all be held low and near, the bodies walked at and the nearest walkers: never stood back for the rest.
            while (walkers.Shot is null && Drop(walkers))
                walkers.Shot = FindStop(walkers.Bodies);
            // Not one far round: walkers come and go within a second or two, and a stop 106° round was let go half way there, the view
            // turning back to the walk's own shot (the bandits' fight, 2944–3027).
            if (walkers.Shot is { } far && Camera.Motion is { } now && MathF.Abs(Shot.Wrap(far.Yaw - now.Current.Yaw)) > ShotFinder.Rad(t.WalkersTurnMost))
                walkers.Shot = null;
            if (walkers.Shot is { } found)
            {
                _mark.Reset(found.Aim);
                _mark.Step(walkers.Mark, t.StopFollow);
                walkers.Mark = _mark.At;
                return Keep(walkers);
            }
        }
        // A result's stop over, nothing due and the action led with the same: kept, till that action's turn moves on. B's plan for
        // it, taken up again, lay over 100° the other way and the view swung there and back (the bandits' battle, Nov 22).
        // Nor relaxed out between two results at one place: the next is known to be coming where the camera looks (the user's note 8191).
        // Held a while past its lead action's end too (StopKeepGap), so a next result there finds the camera where it was.
        if (_stop is { Kind: "result" or "both" } && Lead != _stopLead && _stopLeadSince < 0)
            _stopLeadSince = d;
        if (_stop is { Kind: "result" or "both", Shot: { } held } && (Lead == _stopLead
            || Next is { } nx && Ground(nx.Stop.Mark - held.Aim) <= t.StopKeepNear || d - _stopLeadSince <= t.StopKeepGap))
            return true;
        if (_stop is { Shot: { } ls })
            _lastKept = ls;
        _stop = null;
        return false;

        bool Keep(WatchStop stop)
        {
            _stopLeadSince = -1;
            stop.Away = Camera.Motion is { } here ? Ground(stop.Mark - here.Current.Aim) : 0;
            _stop = stop;
            _stopLead = Lead;
            stop.From = Camera.Motion?.Current.Distance ?? 0;
            // A stop found again (its kind changing as a result joins, or named by the same first beat) keeps its move: chosen afresh,
            // one stop took three moves in four ticks and the drift began again each time.
            if (stop.Shot is { } shot)
            {
                var same = stop.Key is not null ? stop.Key == _movedFor : stop.Kind == "walkers" && _movedFor is null && _stopMove is not null;
                stop.Move = same ? _stopMove : ChooseMove(stop.Kind, Melee(stop), shot);
                (_movedFor, _stopMove) = (stop.Key, stop.Move);
            }
            return stop.Shot is not null;
        }
    }

    private readonly FollowPoint _keptMark = new();
    private int _stopLeadSince = -1;
    private Shot? _lastKept;

    /// <summary>Why result stops weren't kept in place, by count (the harness's).</summary>
    public Dictionary<string, int> KeepRefused { get; } = [];

    private void Why(string why)
    {
        KeepRefused[why] = KeepRefused.GetValueOrDefault(why) + 1;
        LastKeepRefused = why;
    }

    /// <summary>Why the last result's stop wasn't kept in place (<see cref="KeptInPlace"/>), or null where it was: for the harness.</summary>
    public string? LastKeepRefused { get; private set; }

    /// <summary>Result stops kept in place (<see cref="KeptInPlace"/>) and found afresh, for the harness.</summary>
    public int StopsKept { get; private set; }

    public int StopsFound { get; private set; }

    /// <summary>Result stops that took the incumbent as it was (<see cref="KeptFirst"/>), beginning or joined, for the harness; not in <see cref="StopsKept"/> or <see cref="StopsFound"/>.</summary>
    public int KeptFirstCount { get; private set; }

    /// <summary>Results joining a result's stop already begun, and of them those answered by the stop's shot found afresh, for the harness.</summary>
    public int Joins { get; private set; }

    /// <inheritdoc cref="Joins"/>
    public int JoinsRefound { get; private set; }

    /// <summary>
    /// The incumbent a result's stop is asked about first (<see cref="KeptFirst"/>): the stop's own shot where one is featured, else the
    /// goal the camera has now less the drift's turn, which carries on over it (the camera's own plan, the quiet shot, an AI's walk shot,
    /// the own-kept shot). Null before the camera has one.
    /// </summary>
    private Shot? Incumbent() => _stop is { Shot: { } was } ? was
        : Camera.Motion is null ? null : Camera.Goal with { Yaw = Shot.Wrap(Camera.Goal.Yaw - Camera.DriftAngle) };

    /// <summary>
    /// Whether <paramref name="shot"/>, exactly as it is, serves <paramref name="stop"/>: shown with the drift's turn on it, it keeps the
    /// stop's bodies (<see cref="ShotJudge.Keeps"/>, everyone who must be seen framed and seen and the featured within
    /// <see cref="CameraTuning.StopKeepMiddle"/>), it stands as a stop's own shot does, from <see cref="CameraTuning.StopLeast"/> to
    /// <see cref="CameraTuning.StopFar"/>, and the view can turn and pitch to it before the stop's first strike, as
    /// <see cref="BeatShots.FindStop"/> prices reach. Nearer, the director's own shot at 6 kept for a result left the walkers' stop that
    /// followed to widen from 6.1 to the 11.4 it needed under the zoom's caps, a bandit off the frame's edge meanwhile (the bandits' fight
    /// at 11479; no one walked yet as the result's stop began).
    /// </summary>
    private bool Serving(WatchStop stop, Shot shot, int d)
    {
        var t = Tuning;
        if (Camera.Finder is not { } finder || Camera.Motion is not { } m || stop.Bodies.Count == 0
            || shot.Distance < t.StopLeast - 0.05f || shot.Distance > t.StopFar)
            return false;
        var shown = shot with { Yaw = Shot.Wrap(shot.Yaw + Camera.DriftAngle) };
        var seconds = Math.Max(0, stop.First - d) / 60f;
        var view = m.Current;
        var reach = MathF.Max(BeatShots.TurnTime(MathF.Abs(Shot.Wrap(shown.Yaw - view.Yaw)), t),
            MathF.Abs(shown.Pitch - view.Pitch) / ShotFinder.Rad(MathF.Max(t.StopPitchRate, 1e-3f)));
        return reach <= seconds && ShotJudge.Keeps(shown, stop.Bodies, t, finder.Sight);
    }

    /// <summary>
    /// The keep-first question, asked as a result's stop begins or changes its lead beat, before <see cref="KeptInPlace"/> and the
    /// finders: where the incumbent (<see cref="Incumbent"/>) serves the stop as it is (<see cref="Serving"/>), the stop takes it unchanged,
    /// aim included, and keeps the move shown; else nothing is decided here and the existing keeping and finding run as before. A walkers'
    /// stop isn't asked: it finds its own shot from the walkers.
    /// </summary>
    private bool KeptFirst(WatchStop stop, Shot? incumbent, int d)
    {
        if (incumbent is not { } shot || Camera.Motion is not { } m || !Serving(stop, shot, d))
            return false;
        KeptFirstCount++;
        LastKeepRefused = null;
        _stopLeadSince = -1;
        stop.Shot = shot;
        stop.Kept = true;
        stop.KeptFirst = true;
        stop.Away = Ground(stop.Mark - m.Current.Aim);
        // A walkers' stop's pan isn't a result's move: the result there gets its own.
        stop.Move = (Camera.MoveShown ?? _stopMove) is { Kind: not WatchMoveKind.Pan } going ? going : ChooseMove(stop.Kind, Melee(stop), shot);
        stop.From = _stop?.From ?? m.Current.Distance;
        _stop = stop;
        _stopLead = Lead;
        (_movedFor, _stopMove) = (stop.Key, stop.Move);
        return true;
    }

    /// <summary>
    /// A result's stop where the camera already looks (the user's note 8191, Nov 23: "There's just a ton of micro-movements when
    /// Abrecan is getting targeted by the different wolves"): where the stop before was a result's, the new mark is within
    /// <see cref="CameraTuning.StopKeepNear"/> of its aim, and its shot, aimed at the new mark and turned as the drift has it, holds and
    /// sees the new bodies within the stop's rule (no farther than <see cref="CameraTuning.StopFar"/>), the new stop keeps that shot's
    /// yaw, pitch and distance (farther only as holding them needs) and its move, and its aim eases to the mark over
    /// <see cref="CameraTuning.StopKeepFollow"/>. The move isn't chosen again, so the no-repeat rule is between places.
    /// </summary>
    private bool KeptInPlace(WatchStop stop, bool tally = true)
    {
        var t = Tuning;
        void Why(string why)
        {
            if (tally)
            {
                this.Why(why);
                StopsFound++;
            }
        }
        // The result's stop before, or, between stops, the last one's shot, no other stop since: the present view must still see the
        // new bodies, below.
        // Between stops the view may have moved on from that shot (the director's own shot of the next action): the goal it has now is
        // kept, less the drift's turn, which carries on from it, and the move it makes.
        var before = _stop is { Shot: not null } was ? was.Shot : _stop is null && _lastKept is { } lk
            && Camera.Motion is { } look ? (MathF.Abs(Shot.Wrap(look.Current.Yaw - lk.Yaw - Camera.DriftAngle)) <= ShotFinder.Rad(t.StopKeepTurn)
                ? lk : Camera.Goal with { Yaw = Shot.Wrap(Camera.Goal.Yaw - Camera.DriftAngle) }) : (Shot?)null;
        if (before is not { } kept || Camera.Finder is null || Camera.Motion is not { } m)
        {
            Why($"no result before ({_stop?.Kind ?? "none"})");
            return false;
        }
        if (Ground(stop.Mark - m.Current.Aim) > t.StopKeepNear)
        {
            Why("far");
            return false;
        }
        var drifted = Shot.Wrap(kept.Yaw + Camera.DriftAngle);
        var distance = MathF.Max(kept.Distance, StopDistance(stop.Bodies, stop.Mark, drifted, kept.Pitch));
        var shot = kept with { Aim = stop.Mark, Distance = distance };
        if (distance > t.StopFar || !ShotJudge.Serves(shot with { Yaw = drifted }, stop.Bodies, Seen) || !ShotJudge.Serves(shot with { Yaw = drifted, Aim = m.Current.Aim }, stop.Bodies, Seen))
        {
            Why(distance > t.StopFar ? "too far" : !ShotJudge.Serves(shot with { Yaw = drifted }, stop.Bodies, Seen) ? "unseen at mark" : "unseen now");
            return false;
        }
        StopsKept++;
        LastKeepRefused = null;
        _stopLeadSince = -1;
        stop.Shot = kept with { Distance = distance };
        stop.Kept = true;
        stop.Away = Ground(stop.Mark - m.Current.Aim);
        // A walkers' stop's pan isn't a result's move: the result there gets its own.
        stop.Move = (Camera.MoveShown ?? _stopMove) is { Kind: not WatchMoveKind.Pan } going ? going : ChooseMove(stop.Kind, Melee(stop), stop.Shot.Value);
        stop.From = _stop?.From ?? m.Current.Distance;
        _keptMark.Reset(kept.Aim);
        _stop = stop;
        _stopLead = Lead;
        (_movedFor, _stopMove) = (stop.Key, stop.Move);
        return true;
    }

    /// <summary>The walkers' group dropped from, farthest walker first (<see cref="WalkersGroup"/>).</summary>
    private readonly List<Combatant> _groupWalkers = [];

    private readonly List<(Combatant Who, ShotSubject Body)> _groupBodies = [];
    private readonly List<ShotSubject> _walkedAt = [];
    private readonly List<string> _walkedAtNames = [];

    /// <summary>
    /// The walkers' stop's bodies (<see cref="PlanStop"/>): the walkers that matter, each other walker still moving toward a body one
    /// of those closes on, and those bodies, at full weight; its mark. False for none.
    /// </summary>
    private bool WalkersGroup(BattleFrame frame, WatchStop stop)
    {
        _groupWalkers.Clear();
        _groupBodies.Clear();
        _walkedAt.Clear();
        _walkedAtNames.Clear();
        var on = new HashSet<Combatant>();
        for (var i = 0; i < _walkers.Count; i++)
        {
            if (_matters[i] && _closing[i].On is { } o)
                on.Add(o);
        }
        if (on.Count == 0)
            return false;
        for (var i = 0; i < _walkers.Count; i++)
        {
            var (who, at, moving) = _closing[i];
            if (_matters[i] || moving && at is not null && on.Contains(at))
            {
                _groupBodies.Add((who, _walkers[i]));
                if (!_groupWalkers.Contains(who))
                    _groupWalkers.Add(who);
            }
        }
        foreach (var b in frame.Bodies)
        {
            if (on.Contains(b.Combatant))
            {
                _walkedAt.Add(new ShotSubject(b.Centre, b.Combatant.Body.ScaledRadius, 1));
                _walkedAtNames.Add(b.Combatant.Sheet.Name);
            }
        }
        if (_walkedAt.Count == 0)
            return false;
        // Nearest the bodies walked at first, so the farthest is dropped first.
        var middle = ShotFraming.Middle(_walkedAt);
        _groupWalkers.Sort((a, b) => Ground(a.Body.Sphere.Position - middle).CompareTo(Ground(b.Body.Sphere.Position - middle)));
        Fill(stop);
        return true;
    }

    private void Fill(WatchStop stop)
    {
        stop.Bodies.Clear();
        stop.Names.Clear();
        foreach (var (who, body) in _groupBodies)
        {
            if (_groupWalkers.Contains(who))
                stop.Bodies.Add(body);
        }
        stop.Bodies.AddRange(_walkedAt);
        foreach (var who in _groupWalkers)
            stop.Names.Add(who.Sheet.Name);
        stop.Names.AddRange(_walkedAtNames);
        stop.Mark = Vector3.Lerp(ShotFraming.Middle(stop.Bodies), ShotFraming.Middle(_walkedAt), Tuning.WalkedAtPull);
    }

    /// <summary>The farthest walker let go of the group, keeping one at least; false where there was only one.</summary>
    private bool Drop(WatchStop stop)
    {
        if (_groupWalkers.Count <= 1)
            return false;
        _groupWalkers.RemoveAt(_groupWalkers.Count - 1);
        Fill(stop);
        return true;
    }

    private WatchMove? _lastMove, _stopMove;
    private Beat? _movedFor;
    private int _lastOrbit = -1;

    /// <summary>
    /// The watch's move at a stop (docs/systems/cameras.md, "The watch"), from what's filmed, with no RNG, so a replay is exact: walkers
    /// pan; a blow in a melee (its source within <see cref="CameraTuning.WatchMelee"/>) orbits; a result on one body from afar, or with no
    /// source, pushes in. Never the same move the same way as the stop before where another fits: an orbit then takes a push, a push an
    /// orbit, a pan turns the other way. Its way round continues the camera's turn into the stop, so arrival and move are one; where it
    /// came straight in, the other way from the last orbit. An orbit's rate scales with the shot's distance (a close shot turns slower).
    /// </summary>
    /// <summary>Whether a stop's result is a blow in a melee: its source within <see cref="CameraTuning.WatchMelee"/>, not an effect or a defeat.</summary>
    private bool Melee(WatchStop stop)
    {
        var subject = stop.Bodies.FirstOrDefault(b => b.Weight >= 1);
        var sources = stop.Bodies.Where(b => b.Weight < 1).ToList();
        return sources.Count > 0 && sources.Min(s => Ground(s.At - subject.At)) <= Tuning.WatchMelee
            && stop.Key?.Kind is not (BeatKind.Effect or BeatKind.Defeat);
    }

    /// <summary>Every move chosen through the battle, stops' and the director's own shots' alike, with the drawn tick and what it was for.</summary>
    public List<(int D, string For, WatchMove Move)> Moves { get; } = [];

    private int _d;

    internal WatchMove ChooseMove(string kind, bool melee, Shot shot)
    {
        var t = Tuning;
        var sign = -_lastOrbit;
        if (Camera.Motion is { } m)
        {
            // A turn into it worth the name (more than WatchArrival, or the view turning faster than a drift) is carried on; else the other
            // way from the last orbit, so the orbits don't all go one way for want of a reason.
            var toward = Shot.Wrap(shot.Yaw - m.Current.Yaw);
            if (MathF.Abs(toward) > ShotFinder.Rad(t.WatchArrival))
                sign = MathF.Sign(toward);
            else if (MathF.Abs(m.Speeds.Yaw) > ShotFinder.Rad(t.WatchTurn + 3))
                sign = MathF.Sign(m.Speeds.Yaw);
        }
        var orbit = t.WatchTurn * Math.Clamp(shot.Distance / t.WatchOrbitAt, t.WatchOrbitScaleLeast, t.WatchOrbitScaleMost);
        WatchMove Orbit(int way) => new(WatchMoveKind.Orbit, way, orbit);
        WatchMove Push(int way) => new(WatchMoveKind.Push, way, t.WatchPushRate);
        WatchMove move;
        if (kind is "walkers" or "walk")
            move = new WatchMove(WatchMoveKind.Pan, sign, t.WatchPanTurn);
        else
            move = melee ? Orbit(sign) : Push(sign);
        // A push repeats whichever way it carries its slight turn.
        if (_lastMove is { } last && last.Kind == move.Kind && (last.Sign == move.Sign || move.Kind == WatchMoveKind.Push))
        {
            move = move.Kind switch
            {
                WatchMoveKind.Orbit => Push(sign),
                WatchMoveKind.Push => Orbit(sign),
                _ => move with { Sign = -sign },
            };
        }
        _lastMove = move;
        Moves.Add((_d, kind, move));
        // The last orbit's way only: counting a push's slight turn too, a push and an orbit in turn sent every orbit the same way (the rats'
        // fight: push, orbit +, push, orbit +).
        if (move.Kind == WatchMoveKind.Orbit)
            _lastOrbit = move.Sign;
        return move;
    }

    /// <summary>A group of results as a stop: its bodies, their names, its first and last strikes.</summary>
    /// <summary>
    /// A result's stop for <paramref name="feature"/> (and <paramref name="both"/>, held with it), its subject gathered over its lifetime
    /// when <paramref name="last"/> is given: the results scheduled beyond the planning window that will fall within it, by the rule a
    /// result joins a stop by (<see cref="BeatShots.SharesStop"/> with its lead, in order, none between at another place), where the
    /// group <paramref name="last"/> is the last within the window. A stop already begun gathers only those it gathered as it began
    /// (<paramref name="gathered"/>): a result scheduled since joins as it comes within the window.
    /// </summary>
    private WatchStop Whole(StopGroup feature, string kind, StopGroup? both, StopGroup? last, HashSet<Beat>? gathered)
    {
        var stop = Describe(feature, kind);
        if (both is not null)
            Add(stop, both);
        if (last is null || _groups.Count == 0 || _groups[^1] != last)
            return stop;
        // Not for a result shot with its far source in depth beyond it: held for results to come too, the archers' stops lost the source
        // (far sources shown 6 of 8 to 3 of 8).
        foreach (var g in (ReadOnlySpan<StopGroup?>)[feature, both])
            if (g is not null && g.Beats.Any(f => f.Source is { } s && Ground(s - f.Subject) > Tuning.StopNear))
                return stop;
        foreach (var (f, _) in _later)
        {
            if (!BeatShots.SharesStop(last.Lead, f, Tuning))
                break;
            if (gathered is not null && !gathered.Contains(f.Beat))
                continue;
            stop.Gathered.Add(f.Beat);
            // Framed and seen, not featured: the result striking first is centred, as it always was.
            stop.Later++;
            stop.Bodies.Add(BeatShots.Subject(f) with { Weight = Tuning.SourceWeight });
            stop.Names.Add(f.Beat.Subject.Sheet.Name);
            if (f.Source is { } source && f.Beat.Source is { } who)
            {
                stop.Bodies.Add(new ShotSubject(source, who.Body.ScaledRadius, Tuning.SourceWeight));
                stop.Names.Add(who.Sheet.Name);
            }
        }
        return stop;
    }

    /// <summary>Result stops whose whole subject, gathered over their lifetime, no shot within the stop's rule held as they began (<see cref="WatchStop.Narrow"/>), for the harness.</summary>
    public int LifetimeUnserved { get; private set; }

    private WatchStop Describe(StopGroup g, string kind)
    {
        var stop = new WatchStop { Kind = kind, Key = g.Lead.Beat, First = g.First, Last = g.Last };
        Add(stop, g);
        return stop;
    }

    private void Add(WatchStop stop, StopGroup g)
    {
        foreach (var f in g.Beats)
        {
            stop.Bodies.Add(BeatShots.Subject(f));
            stop.Names.Add(f.Beat.Subject.Sheet.Name);
            if (f.Source is { } source && f.Beat.Source is { } who)
            {
                stop.Bodies.Add(new ShotSubject(source, who.Body.ScaledRadius, Tuning.SourceWeight));
                stop.Names.Add(who.Sheet.Name);
            }
        }
        stop.Last = Math.Max(stop.Last, g.Last);
        stop.Mark = ShotFraming.Middle(stop.Bodies);
    }

    /// <summary>
    /// A stop's shot: aimed at the middle of its bodies, low, side-on and near, nearest the way the camera is headed, the turn there priced
    /// by the <paramref name="ticks"/> till its first result strikes (<see cref="BeatShots.FindStop"/>); seen past the bodies where it can be.
    /// </summary>
    private Shot? FindStop(List<ShotSubject> bodies, float? from = null, int? ticks = null, bool inDepth = false)
    {
        if (Camera.Finder is not { } finder || bodies.Count == 0)
            return null;
        var yaw = from ?? (Camera.Motion is { } m ? (m.Moving ? m.Rest.Yaw : m.Current.Yaw) : 0);
        // A camera still turning hard keeps its way round where the shot it comes to rest at, aimed at the stop's mark, holds the stop:
        // a stop found nearest that yaw lay back the other way, and the view turned 100° and came back (the bandits' battle, Nov 22).
        // Only where that shot is low and near as a stop's is: else it's found afresh.
        if (from is null && Camera.Motion is { Moving: true } turning && MathF.Abs(turning.Speeds.Yaw) > ShotFinder.Rad(20)
            && turning.Rest.Pitch <= ShotFinder.Rad(Tuning.StopPitches[0] + 12))
        {
            var rest = turning.Rest;
            var mark = ShotFraming.Middle(bodies);
            var held = rest with { Aim = mark, Distance = StopDistance(bodies, mark, rest.Yaw, rest.Pitch) };
            if (held.Distance <= Tuning.StopFar && ShotJudge.Serves(held, bodies, _shots.Seen(finder.Sight)))
                return held;
        }
        // Low, side-on and near (BeatShots.FindStop); the time before the stop's first strike prices the turn there. Seen past the
        // bodies where it can be, else past the arena alone.
        var seconds = ticks is { } n ? Math.Max(0, n) / 60f : (float?)null;
        var pitch = Camera.Motion?.Current.Pitch ?? ShotFinder.Rad(Tuning.StopPitch);
        var present = Camera.Motion?.Speeds.Yaw ?? 0;
        var found = _shots.FindStop(bodies, yaw, pitch, seconds, finder.Sight, present, inDepth) ?? _shots.FindStop(bodies, yaw, pitch, seconds, null, present, inDepth);
        return found;
    }

    /// <summary>
    /// The stop's shot as the goal: flown to by the capped motion, stood back by the travel's rise while the aim has far to go
    /// (<see cref="CameraTuning.TravelRise"/>), the rise easing in and falling away as the camera nears, so it's smooth in the goal.
    /// </summary>
    private Shot StopShot(Shot goal, WatchStop stop)
    {
        var t = Tuning;
        if (stop.Shot is not { } shot)
            return goal;
        var remaining = Camera.Motion is { } m ? Ground(m.Current.Aim - shot.Aim) : 0;
        var target = remaining < 1 || remaining > t.CutDistance ? 1 : MathF.Min(t.TravelRise, 1 + t.TravelRisePer * remaining);
        // Never standing back past TravelRise times where the camera stood as the stop began: a stop wider already needs no rise.
        target = MathF.Min(target, MathF.Max(1, t.TravelRise * stop.From / MathF.Max(shot.Distance, 1e-3f)));
        // Nor past TravelFar: the rise is a small zoom out, not a stand back (the user's 2588, Nov 23).
        target = MathF.Min(target, MathF.Max(1, t.TravelFar / MathF.Max(shot.Distance, 1e-3f)));
        _rise = target > _rise ? MathF.Min(target, _rise + (t.TravelRise - 1) * t.TravelRiseRate / 60) : target;
        Travelling = remaining >= 1 && remaining <= t.CutDistance;
        // Flown under the travel's own cap, quicker than a turn's, so a flight across the field takes a second and a half, not two.
        // Kept the whole stop, not only while the aim is a unit off: dropped as it arrived, the camera braking under it couldn't stop in
        // time and went past the mark.
        Camera.TravelCap = remaining <= t.CutDistance ? t.TravelAcceleration : null;
        Camera.TurnCap = t.StopTurnAcceleration;
        Camera.TurnTop = t.StopTurnSpeed;
        Camera.Move = stop.Move;
        Framed = $"stop, {stop.Kind}";
        // The stop's shot is the director's: the camera's own cut to a shot of its own isn't made to it.
        Camera.Steady = true;
        // The pitch eased toward the stop's at StopPitchRate from where the camera's was as the watch took it: a stop's shot taking over
        // from a turn's at another height dipped or climbed at up to 60° a second.
        var pitchStep = ShotFinder.Rad(t.StopPitchRate) / 60;
        var from = _stopPitch ?? Camera.Motion?.Current.Pitch ?? shot.Pitch;
        _stopPitch = from + Math.Clamp(shot.Pitch - from, -pitchStep, pitchStep);
        return shot with { Distance = shot.Distance * _rise, Pitch = _stopPitch.Value };
    }

    private static float Ground(Vector3 v) => new Vector2(v.X, v.Z).Length();

    /// <summary>The director's questions (<see cref="ShotJudge"/>): every subject on the screen; and seen past the arena and the bodies.</summary>
    private SightQuestion OnFrame => new() { Lens = Tuning.Lens };

    private SightQuestion Seen => new() { Lens = Tuning.Lens, Sight = Camera.Finder!.Sight };

    /// <summary>
    /// A stop's results' subjects (its bodies weighing 1) within the middle <see cref="CameraTuning.StopCentre"/> of the frame's width: a
    /// move that carries one out toward the edge (a push in, an orbit swinging a pair round) stops short of that.
    /// </summary>
    private SightQuestion Centred => new() { Lens = Tuning.Lens, LeastWeight = 1, Central = Tuning.StopCentre + 0.04f };


    /// <summary>
    /// How far a stop's shot stands to hold its bodies, no nearer than <see cref="CameraTuning.StopLeast"/>, its results' subjects
    /// within the middle <see cref="CameraTuning.StopCentre"/> of the frame, as <see cref="BeatShots.FindStop"/> frames them.
    /// </summary>
    private float StopDistance(List<ShotSubject> bodies, Vector3 aim, float yaw, float pitch)
    {
        var t = Tuning;
        var distance = MathF.Max(t.StopLeast, ShotFraming.DistanceToHold(bodies, aim, yaw, pitch, t.Lens));
        var featured = bodies.Where(b => b.Weight >= 1).Select(b => b with { Radius = 0 }).ToList();
        return featured.Count > 0 && featured.Count < bodies.Count
            ? MathF.Max(distance, ShotFraming.DistanceToHold(featured, aim, yaw, pitch, t.Lens with { Margin = t.StopCentre }))
            : distance;
    }



    /// <summary>Says why it moved, for F3, unless it said so this tick already.</summary>
    private void Moved(string why)
    {
        if (Camera.Intent.Moved is not { Ago: 0 })
            Camera.Intent.Moved = (why, 0);
    }

    /// <summary>F3's drawing of what it held: the beats, the walkers, and whom it leads with.</summary>
    private void FillIntent()
    {
        var intent = Camera.Intent;
        intent.Beats.Clear();
        foreach (var (f, n) in _beats)
            intent.Beats.Add((BeatShots.Subject(f), f.Beat.Kind, n));
        intent.Walkers.Clear();
        intent.Walkers.AddRange(_walkers);
        intent.StopBodies.Clear();
        intent.Stop = null;
        if (Stop is { } stop)
        {
            intent.Stop = ($"stop: {stop.Kind} of {string.Join(", ", stop.Names.Distinct())}{(Travelling ? string.Create(CultureInfo.InvariantCulture, $", flying there, risen {Rise:F2}x") : "")}", stop.Mark);
            intent.StopBodies.AddRange(stop.Bodies);
        }
        intent.NextStop = Next is { } next ? (next.Stop.Mark, next.In) : null;
        (intent.Drift, intent.Travelling) = (Camera.DriftRate * 180 / MathF.PI, Travelling);
        intent.Move = Camera.MoveShown?.ToString();
        intent.Director = Lead is { } a ? $"leading action {a.Index}{(a.Current is { } c ? $", {c.Sheet.Name}'s" : "")}" : "leading nothing";
        if (_hold is { } h)
            intent.Director += string.Create(CultureInfo.InvariantCulture, $"; holding the outcome {(h.Until - _drawn) / 60f:F1} s");
    }
}
