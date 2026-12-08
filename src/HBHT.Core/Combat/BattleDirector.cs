using System.Globalization;
using HBHT.Core.Cameras;
using HBHT.Core.Recording;

namespace HBHT.Core.Combat;

/// <summary>
/// The battle camera's director (docs/systems/battle-camera.md, section 4): a battle drawn from its recording (under Start Early, and
/// under Camera: Enhanced with the original turns) is filmed by the drawing, not the live battle. Each drawn tick it reads a scene of the
/// drawing (<see cref="CameraScene"/>): every body where it's drawn, and the rest (whose turn, its state, its aim) from the tick of the
/// action it leads with: the turn the player plays while it's open, else the oldest action still drawing its own ticks. Then it hands the
/// picture to whichever of the camera's parts has it, by who has the stick (<see cref="PlayerHasStick"/>): the aim while a party member
/// aims at a body (<see cref="BattleAim"/>), the follow camera through the rest of their free turn (<see cref="BattleFollow"/>), the
/// intro's push in or the driver's first plan as a battle begins, the driver while the player watches (<see cref="CameraDriver"/>), and
/// else the camera's turn hold (<see cref="BattleCamera.Hold"/>): a turn's opening, a menu, the player's hand on the camera, a throw's
/// and an area's aims.
/// </summary>
/// <remarks>
/// <b>The stick.</b> In a turn the player plays, drawn on the present, its camera is handed to the battle (<see cref="CombatCamera.Hand"/>),
/// so the stick, the free cursor and a placed area are read against what the player sees (<see cref="BattleDrawing"/>).
/// </remarks>
public sealed class BattleDirector
{
    private readonly Battle _battle;
    private readonly CameraScene _scene = new();
    private readonly BeatShots _shots;

    /// <param name="battle">The battle drawn: its arena, which the shots look across.</param>
    public BattleDirector(Battle battle)
    {
        _battle = battle;
        _shots = new BeatShots(battle.World, CameraScene.FieldOf(battle), Camera.Tuning);
    }

    /// <summary>The camera it films with: the mover, the camera shown and the turn's hold.</summary>
    public BattleCamera Camera { get; } = new();

    /// <summary>Whether one shot can hold beats that play at once: the composer's question (<see cref="IBeatFraming"/>).</summary>
    public BeatShots Framing => _shots;

    /// <summary>Every number it works by.</summary>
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

    /// <summary>Whether the player only watches this tick: the driver has the picture.</summary>
    public bool Watching => Camera.Watching;

    /// <summary>F3's line.</summary>
    public string Status
    {
        get
        {
            var lead = Lead is { } a ? $"action {a.Index}{(a.Current is { } c ? $" ({c.Sheet.Name})" : "")}" : "nothing";
            var who = Aim.Active ? "the aim" : Follow.Active ? "the follow camera" : Driver.Active ? "the driver" : "the turn's hold";
            return Camera.Status + "\n" + string.Create(CultureInfo.InvariantCulture, $"director: leading {lead}; the picture {who}'s");
        }
    }

    /// <summary>The chain's driver, which has the picture while the player watches.</summary>
    public CameraDriver Driver { get; } = new();

    /// <summary>The follow camera, which has the picture in the player's free turn (section 11).</summary>
    public BattleFollow Follow { get; } = new();

    /// <summary>The aim's camera, which has the picture while a party member aims at a body (section 12).</summary>
    public BattleAim Aim { get; } = new();

    /// <summary>
    /// Whether the player has the stick (docs/systems/battle-camera.md, section 4): the battle waits on them, not for its end, in a turn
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
    /// shown holds). Not an area placed (state 11), whose reticle the turn's hold aims at.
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
                // is asked (CameraTuning.PlannerAimThrown), the turn's hold aiming at the cursor meanwhile, as at the area's reticle.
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

    /// <summary>A drawn tick: films <paramref name="frame"/>, the drawing composed, and returns the camera drawn.</summary>
    public DrawnCamera Step(BattleComposer composer, BattleFrame frame)
    {
        var t = Tuning;
        var actions = composer.Actions;
        var d = composer.Drawn;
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
        var tick = lead is null ? frame.Tick : Math.Clamp(lead.TickAt(d), Math.Max(lead.First, actions.Kept), actions.Last);
        // Over as drawn: the battle run ahead has its outcome, and the action drawing is its last (or none is).
        var facts = (actions[tick].Facts ?? SceneFacts.None) with
        {
            Over = SceneFacts.Decided(_battle) && (lead is null || actions.Actions.Count == 0 || ReferenceEquals(lead, actions.Actions[^1])),
        };
        _scene.Begin(_battle.World, CameraScene.FieldOf(_battle), _battle.Origin, facts);
        foreach (var b in frame.Bodies)
            _scene.Add(new SceneBody(b.Combatant, b.Centre, b.Combatant.Body.ScaledRadius, b.Heading, b.Standing));

        // The driver (docs/systems/battle-camera.md, section 10): while no turn of the player's is open it has the picture. Who has the
        // stick is the battle's own account (PlayerHasStick), not the composer's Live: Live is null through a battle's first turn
        // (scheduled without being opened), and set through the blow that ends the battle (never closed).
        // The aim (section 12): a party member aiming at one body (a blow, a ranged attack, a throw, a spell on one; AimCursor), one pose a
        // target chosen as the menu opens, fixed till it closes; backed out, it pans back to the pose it opened from before the follow
        // camera or the opening takes the picture again.
        // The way the camera last moved, while the driver has the picture, for the next plan's start (rule 9).
        if (Camera.Motion is { } seen)
            Driver.Saw(seen, d);
        if (PlayerHasStick(composer) && _scene.Current is { } aimer && !_scene.Controlled(aimer) && Camera.Motion is { } aiming)
        {
            if (AimCursor(aimer) is { } cursor)
            {
                Driver.End();
                Follow.End();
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
                return Drawn();
            }
            if (_scene.State == CombatState.Turn && Aim.Active && Aim.Of == aimer && Aim.Return(aiming, !_battle.StickCentred, t, out var back))
            {
                Follow.End();
                Camera.Aimed(back, Aim.Line, [_scene.Sphere(aimer)]);
                return Drawn();
            }
        }
        // Committed mid-pan: the pan isn't broken off (rules 9 and 10). The sequence rides it to the aim's pose chosen and plans from there.
        if (Aim.Active && !Aim.Returning && !PlayerHasStick(composer))
            Driver.Offer(Aim.Lead());
        Aim.End();

        // The follow camera (section 11): the player's turn open, the character moved since it opened (the opening's pose is the turn
        // hold's till then), no aim and no hand on the camera. Trek's camera writes the drawn camera, and the mover is kept on what it shows.
        if (PlayerHasStick(composer) && _scene.State == CombatState.Turn && _scene.Current is { } mine && !_scene.Controlled(mine)
            && Camera.TurnOf == mine && !Camera.Opening && !Camera.Released && Camera.Motion is { } followed)
        {
            Driver.End();
            var followedAt = WallTimes.Start();
            Follow.Step(Camera.Camera, followed, _scene, mine, _scene.Centre(mine), _scene.Heading(mine), !_battle.StickCentred, t);
            WallTimes.Stop(WallTimes.Part.Follow, followedAt);
            Camera.Intent.Moved = (Follow.Line, 0);
            return Drawn();
        }
        Follow.End();

        // The battle's intro (sections 10 and 11). A party member's first turn: one push in onto the turn's opening, chosen now, arriving
        // at rest as the fade in ends, so the turn opens on it uncut. Any other first action: the driver's first plan, from a free start,
        // drawn from this tick.
        if (frame.State == CombatState.Intro && _scene.Current is { } firstTurn && !_scene.Controlled(firstTurn) && !_scene.Freed(firstTurn))
        {
            Driver.End();
            var introAt = WallTimes.Start();
            var pushed = Driver.Intro(firstTurn, _scene.Facts.IntroLeft, composer, _battle, t);
            WallTimes.Stop(WallTimes.Part.Intro, introAt);
            if (pushed is { } intro)
            {
                Camera.Start(_scene, intro.Pose);
                var (aimSpeed, yawSpeed, pitchSpeed, distanceSpeed) = CameraDriver.Speeds(intro.Pose, intro.Next);
                Camera.Motion!.Take(intro.Pose, aimSpeed, yawSpeed, pitchSpeed, distanceSpeed);
                Camera.Aimed(intro.Pose, $"intro: pushing in onto {firstTurn.Sheet.Name}'s opening, {_scene.Facts.IntroLeft} ticks left", [_scene.Sphere(firstTurn)]);
                return Drawn();
            }
        }
        // A battle whose first action is watched: the driver's first plan from a free start, on the first drawn tick its timeline holds a
        // moment. Before that (the run ahead fills in the first action's parts over the intro's first five or six drawn ticks, the fade
        // in from black at 2% to 8%), there's nothing to plan and the original's camera is shown as it is, as Camera: Original would.
        if (Camera.Motion is null && !PlayerHasStick(composer))
        {
            var openAt = WallTimes.Start();
            var first = Driver.Open(composer, _battle, t);
            WallTimes.Stop(WallTimes.Part.Open, openAt);
            if (first is not { } opened)
                return facts.Original;
            WallTimes.Once("the first plan at once", openAt);
            Camera.Start(_scene, opened);
        }
        if (!PlayerHasStick(composer) && Camera.Motion is { } driven)
        {
            Camera.Direct(true);
            var drivenAt = WallTimes.Start();
            var goal = Driver.Step(composer, _battle, driven, t, out var cutNow);
            WallTimes.Stop(WallTimes.Part.Driver, drivenAt);
            Camera.Driven(goal, cutNow, Driver);
            return Drawn();
        }
        Driver.End();
        Camera.OpeningReserve ??= () => Driver.OpeningReserve;
        // The rest of the player's turn (section 4): the opening's hold, a menu, the hand on the camera, a throw's or an area's aim.
        Camera.Hold(_scene, facts.Original, composer.Live is null, (who, last, now) =>
        {
            var openingAt = WallTimes.Start();
            var opening = Driver.Opening(who, last, now, composer, _battle, t);
            WallTimes.Stop(WallTimes.Part.Opening, openingAt);
            return opening;
        });
        return Drawn();
    }

    private DrawnCamera Drawn()
    {
        var placed = Camera.Camera;
        return new DrawnCamera(placed.Position, placed.Aim, placed.LookXZ);
    }
}
