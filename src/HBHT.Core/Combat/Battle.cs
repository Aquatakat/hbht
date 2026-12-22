using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.Cameras;
using HBHT.Core.Chunks;
using HBHT.Core.Controls;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

/// <summary>
/// A battle (<c>Combat.Current</c>, <c>0x800E0BF0</c>, the original's struct of 0x544C bytes, and the machine of 32 states
/// that drives it, <see cref="CombatState"/>): its arena, the enemy list, the combatants on their spawns, the leader, the
/// flee points, the arena's grid, whose turn it is, the log, the camera and the fade. <see cref="Begin"/> builds one from a
/// <see cref="BattleSetup"/> as <c>Combat.Init</c> and <c>Combat.Setup</c> do, and <see cref="Tick"/> steps the state.
/// docs/systems/combat.md maps the original's.
/// </summary>
public sealed partial class Battle
{
    /// <summary>The combatants a battle holds (<c>Combat.Bodies</c>, 14 by slot).</summary>
    public const int SlotCount = 14;

    /// <summary>
    /// The enemies there's room for on the field at once, a spawn letter and a tall bar each; the combat record says how many there are
    /// (<see cref="EnemyCounts.OnField"/>). The rest of the list are reserves.
    /// </summary>
    public const int OnField = 4;

    /// <summary>The enemies there's room for in the list (the setup block's 12 IDs); the combat record says how many come (<see cref="EnemyCounts.Most"/>).</summary>
    public const int MaxEnemies = 12;

    private readonly Combatant?[] _slots = new Combatant?[SlotCount];
    private readonly List<string> _problems = [];

    private Battle(GameState game, BattleSetup setup, Arena arena, CollisionWorld world, IReadOnlyList<RecordId> enemies)
    {
        Game = game;
        Setup = setup;
        Arena = arena;
        World = world;
        Enemies = enemies;
        Grid = new ArenaGrid();
        Lines.Cue = Cue;
        Numbers.Cue = Cue;
    }

    /// <summary>
    /// What presents the battle, whom its one-offs are cued to (ADR 0019): the runtime, or a test's or the editor's recorder; none
    /// headless. The session gives it its own as the battle begins.
    /// </summary>
    public ICombatHost? Host { get; set; }

    /// <summary>The session's account of plans the camera searched on the worker, which a tape keeps and a replay lands by; none, as
    /// played without a session (<see cref="SearchTape"/>).</summary>
    public SearchTape? Searches { get; set; }

    /// <summary>
    /// Takes the settings that change how a battle plays, for a session's and for a measured one (docs/systems/battle-balance.md#variants).
    /// </summary>
    public void Play(SessionSettings settings)
    {
        Pace = settings.Pace;
        Movement = settings.Movement;
        Turns = settings.CombatTurns;
        AiMode = settings.BattleAi;
    }

    /// <summary>What's told of its turns, to measure it: none in play (<see cref="IBattleWatch"/>).</summary>
    public IBattleWatch? Watch { get; set; }

    /// <summary>
    /// How many animation ticks the body the player steers in a turn plays per tick (<see cref="Body.Pace"/>), 1 being the
    /// original's: the Pace setting's, which the session gives it as trek's player's. Every other body, and the steered one once
    /// it attacks, casts or its turn ends, plays at the original's.
    /// </summary>
    public float Pace { get; set; } = 1;

    /// <summary>How the combatants move: the Movement setting (<see cref="SessionSettings.Movement"/>).</summary>
    public MovementMode Movement { get; set; }

    /// <summary>
    /// How its turns are drawn: Combat Turns, the setting (<see cref="SessionSettings.CombatTurns"/>).
    /// </summary>
    public CombatTurns Turns { get; set; }

    /// <summary>
    /// Whether the battle is drawn from its recording, run ahead of the drawing till it waits on the player (<see cref="BattleDrawing"/>):
    /// under Start Early, and under Camera: Enhanced, where the original turns are drawn one after another as recorded so the camera can
    /// film them knowing how each ends. Camera: Original with the original turns is stepped live.
    /// </summary>
    public bool FromRecording =>
        Turns == CombatTurns.StartEarly || CombatCamera.Style == CameraStyle.Enhanced;

    /// <summary>Whether the music waited for the fade on the last tick (<c>Bgm.Update</c>): the fade as the tick began.</summary>
    public bool MusicHeld { get; private set; } = true;

    /// <summary>
    /// Whether the battle waits on the player: a turn the player plays, from its walk and aim to its held menus and Troubadour's prompt;
    /// the pause; Sense Aura's popup, which waits for a press; or the battle's end. Under Start Early the core runs ahead of the drawing
    /// until it does (<see cref="BattleDrawing"/>).
    /// </summary>
    public bool WaitsOnPlayer => Over || Aura is not null || Menu is not null || PlayersTurn(State) || State == CombatState.Pause;

    /// <summary>Whether a state is a turn the player plays: its walk and aim, its held menus and the Troubadour's prompt.</summary>
    public static bool PlayersTurn(CombatState state) => state is CombatState.Turn or CombatState.TargetAttack or CombatState.TargetThrown
        or CombatState.TargetSpell or CombatState.PlaceArea or CombatState.TroubadourPrompt or CombatState.MenuSpells or CombatState.MenuItems;

    /// <summary>A one-off to whatever presents the battle.</summary>
    internal void Cue(CombatCue cue) => Host?.Cue(cue);

    public GameState Game { get; }

    /// <summary>What it was started from.</summary>
    public BattleSetup Setup { get; }

    /// <summary>Its arena.</summary>
    public Arena Arena { get; }

    /// <summary>The arena's loaded collision.</summary>
    public CollisionWorld World { get; }

    /// <summary>
    /// What the battle camera's lens takes as solid: the arena's drawn surfaces as the battle began, within
    /// <see cref="CameraArena.Reach"/> of the battlefield (docs/systems/battle-camera.md, section 8). Null where the battle was begun with
    /// none (tests of the rules), where the lens sees nothing.
    /// </summary>
    public LensWorld? Lens { get; private set; }

    /// <summary>
    /// The enemy list (<c>+0x28</c>, the setup block's): the first four start on the field, the rest are reserves, in order.
    /// </summary>
    public IReadOnlyList<RecordId> Enemies { get; }

    /// <summary>The combatants by slot (<c>+0x52D0</c>): the party's from 0, then the enemies on the field.</summary>
    public IReadOnlyList<Combatant?> Slots => _slots;

    /// <summary>The combatants in play, by slot.</summary>
    public IEnumerable<Combatant> Combatants => _slots.OfType<Combatant>();

    /// <summary>The party's size (<c>+0x03</c>).</summary>
    public int PartySize { get; private set; }

    /// <summary>The enemies on the field at the start (<c>+0x05</c>).</summary>
    public int EnemiesOnField { get; private set; }

    /// <summary>The next reserve's place in <see cref="Enemies"/>, or the list's length with none left (<c>+0x07</c>).</summary>
    public int NextReserve { get; internal set; }

    /// <summary>The enemies' leader (<c>+0x10</c>): the first with the highest base Intelligence.</summary>
    public Combatant? Leader { get; private set; }

    /// <summary>
    /// Whether the arena has flee points, any of its AI's, 1.0's <c>flee0</c>–<c>flee7</c> (<c>+0x5440</c>): not arenas 17 and 20, where
    /// enemies can't flee. The AI finds them by name (<see cref="FlightRules.PointNames"/>).
    /// </summary>
    public bool HasFleePoints { get; private set; }

    /// <summary>The turn order (<c>+0x30</c>).</summary>
    public TurnOrder Order { get; } = new();

    /// <summary>
    /// A thrown weapon's or a flask's free cursor in the arena's cells as the player aims it (state 18): the original's focus
    /// (<c>+0x18</c>, <c>+0x1C</c>) as that aim uses it. The camera looks at it, the aim's marker stands on it and set A picks the
    /// candidate nearest it (<see cref="MoveAimCursor"/>). It starts on the cursor's target, or with a potion its drinker.
    /// </summary>
    public Vector2 ThrownAim { get; private set; }

    /// <summary>
    /// A placed area's centre in the arena's cells as the player places it (state 11): the original's focus as that aim uses it. Set B
    /// is built about it for a placed spell the player's combatant has selected, in state 11 and before it, when it rests where the
    /// combatant stands; the camera looks at it in state 11 and the aim's marker stands on it in states 10 and 11.
    /// </summary>
    public Vector2 AreaAim { get; private set; }

    /// <summary>
    /// Every aim back on <paramref name="c"/> (<see cref="FocusAt"/>): as a turn begins, as the player's combatant reads its body, as
    /// an aim is put away or paused, as a placed area is begun, and as an arrow leaves.
    /// </summary>
    internal void FocusOn(Combatant c) => FocusAt(c.Cell);

    /// <summary>
    /// Every aim at one point, the player's (<see cref="ThrownAim"/>, <see cref="AreaAim"/>) and the AI's (<see cref="AiAreaCentre"/>):
    /// the original keeps them in one focus (<c>+0x18</c>, <c>+0x1C</c>), which each of these sets and only its own aim moves after, so
    /// each reads what the original's would.
    /// </summary>
    internal void FocusAt(Vector2 at) => ThrownAim = AreaAim = AiAreaCentre = at;

    /// <summary>
    /// The centre a placed area of <paramref name="c"/>'s is cast about: the AI's (<see cref="AiAreaCentre"/>) for one it plays, the
    /// player's (<see cref="AreaAim"/>) otherwise.
    /// </summary>
    internal Vector2 AimCentre(Combatant c) => c.Controlled ? AiAreaCentre : AreaAim;

    /// <summary>The arena's grid (<c>+0x3C</c>).</summary>
    public ArenaGrid Grid { get; }

    /// <summary>The state (<c>Combat.State</c>, <c>0x800D9454</c>).</summary>
    public CombatState State { get; private set; } = CombatState.Intro;

    /// <summary>Where a walking or turning state goes on to (<c>Combat.NextState</c>, <c>0x800D9455</c>).</summary>
    public CombatState NextState { get; private set; }

    /// <summary>Whose turn it is (<c>+0x2C</c>).</summary>
    public Combatant? Current { get; internal set; }

    /// <summary>The combatants in play (<c>+0x01</c>), for the turn order's indexes.</summary>
    internal int InPlay => PartySize + EnemiesOnField;

    /// <summary>Of them, those able to act, the party's and the enemies' (<c>+0x02</c>, <c>+0x04</c>, <c>+0x06</c>).</summary>
    public (int All, int Party, int Enemies) ActiveCounts { get; internal set; }

    /// <summary>
    /// Whether the party can flee: the combat record's say by where the battle comes from (<see cref="BattleSetup.CanFleeBy"/>), then the
    /// bosses' and the battle's own rules' (<c>0x800D9481</c>).
    /// </summary>
    public bool CanFlee { get; private set; }

    /// <summary>
    /// The camera shown (camera mode 4), which the zone engine draws from and the stick and the aim are read against: the original's, or
    /// under Camera: Enhanced the enhanced camera's (<see cref="CombatCamera.Shown"/>).
    /// </summary>
    public FollowCamera Camera => CombatCamera.Shown;

    /// <summary>
    /// A look to read the stick against in place of the camera shown's (the walk, a thrown or ranged aim's cursor, an area's): a tape
    /// replayed on its path under another camera reads it against the look the player steered by (<see cref="Headless.HeadlessHost.TapeSamePath"/>).
    /// Null, the game's: the camera shown.
    /// </summary>
    public Vector2? SteerBy { get; set; }

    /// <summary>The look the stick is read against: <see cref="SteerBy"/>, else the camera shown's; kept for the tape (<see cref="TakeSteered"/>).</summary>
    private Vector2 StickLook => (_steered = SteerBy ?? Camera.LookXZ).Value;

    private Vector2? _steered;

    /// <summary>The look the stick was last read against since this was last asked, if it was read: what a tape keeps, to the bit.</summary>
    public Vector2? TakeSteered()
    {
        var look = _steered;
        _steered = null;
        return look;
    }

    /// <summary>What moves the camera (<c>ProcessCombatCamera</c>).</summary>
    public CombatCamera CombatCamera { get; private set; } = null!;

    /// <summary>The screen's fade: in as the battle starts, out as it leaves.</summary>
    public ScreenFade Fade { get; } = new();

    /// <summary>Every line the log box has said, oldest first (<see cref="CombatLog.History"/>).</summary>
    public IReadOnlyList<string> Log => Lines.History;

    /// <summary>The log box's lines: the one shown, the one queued and the third (<see cref="CombatLog"/>).</summary>
    public CombatLog Lines { get; } = new();

    /// <summary>The battle screen: the portraits, the log box and the radar (<c>combatgui.cpp</c>).</summary>
    public Ui.CombatGui Gui { get; private set; } = null!;

    /// <summary>What the original would crash on or can't do, which the port goes on past.</summary>
    public IReadOnlyList<string> Problems => _problems;

    /// <summary>
    /// Whether it has left, as <see cref="Outcome"/> says: for trek, after a win, a non-lethal loss or fleeing (states 16 and 20), or for
    /// the game over script (21). Whoever runs it hears so from its step (<see cref="BattleStep.Ended"/>).
    /// </summary>
    public bool Over => State is CombatState.Leave or CombatState.LeaveFled or CombatState.LeaveToScript;

    /// <summary>Whether the party fled (<c>Zones.Fled</c>, <c>0x800D9376</c>), which trek reads as it's built again.</summary>
    public bool Fled => State == CombatState.LeaveFled;

    /// <summary>Whether the pause menu is due, from a turn (state 14), once its two frames have passed (<c>Combat.IdleFrames</c>).</summary>
    private bool PauseDue => State == CombatState.Pause && _idle >= Cadence.Frames(PauseFrames);

    /// <summary>Whether the pause menu from a turn (state 14) is up or due.</summary>
    public bool PausedFromTurn => State == CombatState.Pause;

    /// <summary>
    /// Whether Start now opens the pause menu from a turn (<see cref="Pause"/>): in a turn or aiming in one, the screen not fading, no held
    /// menu or Sense Aura's popup up. Elsewhere Start brings up the short pause, which the rules never see (<see cref="BattleDrawing.PausesShort"/>).
    /// </summary>
    public bool TurnPausable => !Fade.Fading && !Over && Menu is null && Aura is null
        && State is CombatState.Turn or CombatState.TargetAttack or CombatState.TargetThrown or CombatState.TargetSpell
            or CombatState.PlaceArea or CombatState.TroubadourPrompt;

    /// <summary>
    /// Whether Start does nothing at all, the battle being drawn as it stands: a held menu takes no Start (its handler's default), nor
    /// does Sense Aura's popup, which any press closes first; nor the pause menu from a turn, up or due.
    /// </summary>
    public bool StartDead => Menu is not null || Aura is not null || State == CombatState.Pause;

    /// <summary>The frames the pause waits before the menu (<c>Combat.IdleFrames</c>, <c>0x800DB0AC</c>).</summary>
    public const int PauseFrames = 2;

    /// <summary>Ticks in a pause, counting to its menu.</summary>
    private int _idle;

    /// <summary>Shows a line in the log box at once (<c>Combat.ShowLog</c>), which notes and cues it (<see cref="CombatLog"/>).</summary>
    internal void Write(string line, LineKind kind = LineKind.Event) => Lines.Show(line, kind);

    /// <summary>
    /// Start in a turn (<c>Combat.HandleCancelAndPause</c>, <c>0x80083D34</c>): the pause menu with the Party tab and Flee (state 14),
    /// to come back to the turn (<see cref="TurnPausable"/>). 1.0's Start from any other state, its state 27 (<c>Combat.RequestPause</c>),
    /// which changed the fight, is the short pause's, outside the rules (docs/systems/combat.md, Start outside a turn).
    /// </summary>
    public bool Pause()
    {
        if (!TurnPausable)
            return false;
        // Combat.HandleCancelAndPause: from aiming too, the camera back on the combatant, and the pause comes back to the turn.
        if (State != CombatState.Turn)
        {
            CameraOwner = Current;
            _aimTurn = null;
            if (Current is { } aiming)
                FocusOn(aiming);
            State = CombatState.Turn;
        }
        State = CombatState.Pause;
        NextState = CombatState.Turn;
        _idle = 0;
        return true;
    }

    /// <summary>
    /// The pause menu has rolled up (<c>PauseMenu.Frame</c>'s state 9): with <paramref name="flee"/>, from a turn's pause
    /// while the party can flee, the battle leaves for trek, fled (state 20; the original shows no line for it); otherwise
    /// it goes back to the state it paused.
    /// </summary>
    public void Unpause(bool flee)
    {
        if (State == CombatState.Pause && flee && CanFlee)
        {
            Notify(BattleEvents.Fled, About, outcome: BattleOutcome.Fled);
            EndAs(BattleOutcome.Fled, CombatState.LeaveFled);
        }
        else if (State == CombatState.Pause)
            State = NextState;
    }

    /// <summary>
    /// One tick (<c>Combat.Frame</c>): the controls, the bodies (each held in its field and pushed out of the others,
    /// <c>ProcessPlayers</c>), the camera, then the state's step, and the fade.
    /// </summary>
    /// <param name="arena">The zone engine the arena is loaded in.</param>
    /// <param name="readInput">The player's controls, read only in a turn the player plays, once the screen has faded in.</param>
    /// <returns>Whether it goes on, its pause menu is due, or it has ended.</returns>
    /// <remarks>
    /// It asks the views nothing (Start Early): the combatants' and the spells' visuals' actors are the core's (<see cref="Combatant.Actor"/>,
    /// <see cref="SpellFxVisual.Actor"/>), a missile leaves the hand's locator as the core poses it, and the visuals' emitters run as
    /// long as the core works out. So a battle plays tick for tick the same with the runtime drawing it or without.
    /// </remarks>
    public BattleStep Tick(ZoneEngine arena, Func<PlayerInput>? readInput = null)
    {
        // Combat.HoldForMessage: while "Enemy reinforcements flee" holds the battle, its controls and states wait.
        var held = Lines.StepHold();
        // Combat.Controls: the controls come first, once the screen has faded in.
        if (!Fade.Fading && !held)
        {
            switch (State)
            {
                case CombatState.Turn:
                    InputTurn(readInput?.Invoke() ?? default);
                    break;
                case CombatState.TargetThrown:
                    MoveAimCursor(readInput?.Invoke() ?? default);
                    break;
                case CombatState.PlaceArea:
                    MoveArea(readInput?.Invoke() ?? default);
                    break;
                case CombatState.Facing when _turning && Current is { } facing:
                    // Combat.InputFacing: the body's turn is snapped to its goal.
                    facing.Body.Heading = facing.Facing;
                    break;
            }
        }
        if (State is CombatState.TargetAttack or CombatState.TargetSpell && _aimTurn is { } aim && Current is { } aiming && aiming.Body.TurnToward(aim))
            _aimTurn = null;
        // Bgm.Update waits for the fade, so the battle's music starts once it's in: the drawing holds it (BattleDrawing).
        MusicHeld = Fade.Fading;
        // Camera.Listener: the bodies are heard from the battle's camera as it stands, before they step.
        var keys = arena.Keys;
        (keys.Eye, keys.Aim) = (Camera.Position, Camera.Aim);
        var crowd = Crowd();
        for (var i = 0; i < crowd.Count; i++)
        {
            var combatant = _crowd[i];
            var start = combatant.Body.Sphere.Position;
            // A freed body, fading (body flag 0x100), isn't a combatant's any more: ProcessPlayers no longer steps its actor
            // (0x800130F0), so it holds the pose it had, and Combat.AfterFrame no longer sees it.
            combatant.Body.Movement = Movement;
            if (combatant.Freed)
            {
                combatant.Body.Step(World, IActorMotion.Still);
                HBHT.Core.Movement.Crowd.Push(crowd, i, start);
                continue;
            }
            combatant.Audio.Weapon = combatant.Sheet.Equipment.Weapon?.Item is { Record.Model: not null, Weapon: { } weapon } ? weapon.Sounds : null;
            var animation = keys.Sounding(combatant.Motion, combatant.Audio, combatant.Sounds, combatant.Body.Sphere);
            // A body that has fallen holds its last frame; one a web or hold keeps doesn't step its idle (Body.IsHeld, 0x80012754).
            var still = combatant.Fallen || combatant.PoseHeld && combatant.Body.Request == 0 && combatant.Audio.Request == 0;
            // ProcessPlayers reads the frame before the actor steps for an attack's strike.
            var strikes = AtStrike(combatant, animation);
            combatant.Body.Pace = State == CombatState.Turn && combatant == Current && !combatant.Controlled ? Pace : 1;
            combatant.Body.Step(World, still ? IActorMotion.Still : animation);
            HBHT.Core.Movement.Crowd.Push(crowd, i, start);
            AfterBodies(combatant, animation, strikes);
            if (_cast is { Started: false } waiting && waiting.Caster == combatant)
                StepCastStart(waiting, animation);
        }
        CombatCamera.Step(this);
        // The arena's map sounds and weather go on at the drawing's pace (BattleDrawing), not the battle's (Start Early).
        if (!held)
            Step();
        // Combat.AfterFrame: the Shadow reaching its merger, at every frame's end; any body touching the one its entity touches.
        CheckTouches();
        StepMarks();
        // ProcessPlayers moves each body's tint on, after the marks, before the spells' visuals.
        foreach (var c in Combatants)
            c.Tint.Step();
        Fx.Tick();
        Numbers.Tick();
        Fade.Step();
        Gui.Tick(this);
        return Over ? new BattleStep.Ended(Outcome)
            : PauseDue ? new BattleStep.Paused(PartyTab: true, CanFlee)
            : BattleStep.Ran;
    }

    private readonly List<Combatant> _crowd = [];

    /// <summary>The freed bodies still fading (<see cref="Combatant.Fading"/>), which a reserve may have taken the slots of.</summary>
    private readonly List<Combatant> _fading = [];

    /// <summary>
    /// The combatants' bodies as they push each other, in the order they were made: those in the battle, and the freed still fading
    /// (<c>ProcessPlayers</c>, <c>0x80012CA4</c>: its <c>+0x708</c> less the tick, the body freed, <c>FreePlayer</c>, once it's
    /// under 1, before it moves), which push and are pushed as any body is (only a body that's off or flagged <c>0x400</c> isn't).
    /// </summary>
    private List<CrowdMember?> Crowd()
    {
        foreach (var c in _fading)
        {
            if (--c.Fading == 0)
            {
                c.OnField = false;
                Cue(new CombatantGone(c, c.Gone));
            }
        }
        _fading.RemoveAll(c => c.Fading == 0);
        _crowd.Clear();
        // A reserve that has taken a fading body's slot has a body of its own, made after it (AllocPlayer's first free one).
        _crowd.AddRange(_fading.Concat(Combatants.Where(c => !c.Freed)).OrderBy(c => c.Slot));
        return [.. _crowd.Select(c => (CrowdMember?)new CrowdMember(c.Body.Sphere, c.Body.Scale, null))];
    }

    /// <summary>The state's step.</summary>
    private void Step()
    {
        switch (State)
        {
            case CombatState.Intro when !Fade.Fading:
                // Combat.StateIntro: a turn for a combatant the player controls, the AI's for one it plays. It sets the
                // state alone, not the state to go on to.
                State = Current is { Controlled: true } ? CombatState.AI : CombatState.Turn;
                break;
            case CombatState.AI when Current is { } current:
                StepAI(current);
                break;
            case CombatState.Moving:
                StepMoving();
                break;
            case CombatState.Rest or CombatState.Perform:
                StepRest();
                break;
            case CombatState.MenuSpells or CombatState.MenuItems:
                StepMenu();
                break;
            case CombatState.Facing:
                StepFacing();
                break;
            case CombatState.Action:
                StepAction();
                break;
            case CombatState.Cast:
                StepFlight();
                break;
            case CombatState.Result:
                StepResult();
                break;
            case CombatState.Victory when !Fade.Fading:
                StepVictory();
                break;
            case CombatState.Defeat when !Fade.Fading:
                StepDefeat();
                break;
            case CombatState.DefeatWait:
                StepDefeatWait();
                break;
            case CombatState.Pause:
                // Combat.IdleFrames: the menu comes once its two frames have passed.
                if (++_idle == Cadence.Frames(PauseFrames))
                    Cue(new BattlePaused(PartyTab: true, CanFlee));
                break;
            case CombatState.EndNow:
            case CombatState.EndFade when !Fade.Fading:
                LeaveInterrupted();
                break;
            case CombatState.EndHold:
                StepEndHold();
                break;
            case CombatState.EndTurn when Current is { } ending:
                // Combat.StateEndTurn (0x80022764): a weapon changed or a flask taken in hand in the pause menu.
                EndTurn(ending);
                break;
        }
    }

}
