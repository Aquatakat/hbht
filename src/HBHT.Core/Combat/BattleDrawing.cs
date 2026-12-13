using System.Diagnostics;
using System.Numerics;
using HBHT.Core.Audio;
using HBHT.Core.Cameras;
using HBHT.Core.Chunks;
using HBHT.Core.Recording;
using HBHT.Core.Ui;
using HBHT.Core.Trek;

namespace HBHT.Core.Combat;

/// <summary>
/// Draws a battle from its recording (Start Early): it steps the battle, records each tick as a frame (<see cref="BattleRecorder"/>), and
/// draws one frame a tick, handing its one-offs to whatever presents the battle, playing its sounds, and moving its drawn camera, which
/// the arena's map sounds, weather and the views go by. The views read <see cref="Frame"/> alone.
/// </summary>
/// <remarks>
/// <para>Under Original each tick's frame is drawn on the tick it's made, and the battle plays as it always has. But under Camera: Enhanced
/// (<see cref="FromRecording"/>) it's run ahead as under Start Early and its actions drawn one after another, each
/// as the one before ends, a tick drawn for a tick recorded (<see cref="BattleComposer.Overlaps"/>), so the director films it knowing how
/// each turn ends. In every setting Start off the player's drawn turn brings up the short pause (<see cref="PausesShort"/>), and A in a walk skips only the
/// drawing (<see cref="Press"/>).</para>
/// <para>
/// Under Start Early, while the battle doesn't wait on the player (<see cref="Battle.WaitsOnPlayer"/>), it's stepped ahead of the drawing,
/// as many ticks a tick as <see cref="Budget"/> allows, up to <see cref="MaxAhead"/> frames ahead. The recording is cut into actions, one
/// a turn (<see cref="BattleActions"/>), and each starts drawing as soon as it shares no body still drawing with an earlier one and no
/// body it draws comes within reach of one another action draws where the recording didn't have them so. Each drawn tick is composed
/// (<see cref="BattleComposer"/>): every body from the action it's involved in then, or idling on its own clock; the
/// numbers, missiles and spells' actors from the action that began them; the camera, the fade and the rest of the battle's own from the
/// newest action drawing; and every one-off once, as its timeline reaches it. Once the battle waits on the player it's stepped no further
/// till the drawing has caught up, so a turn the player plays opens, and the battle's end comes, only as the drawing reaches them. The
/// rules run tick for tick in Original's order with the same random numbers either way; only when each tick is drawn differs.
/// </para>
/// </remarks>
public sealed class BattleDrawing
{
    private readonly ICombatHost? _host;
    private readonly ISoundOutput? _audio;
    private readonly Dictionary<SoundHandle, SoundHandle> _playing = [];
    private readonly BattleComposer _composer;
    private int _stepped = -1;

    /// <param name="battle">The battle, begun with <paramref name="recorder"/> as its host.</param>
    /// <param name="host">What presents the battle's one-offs as they're drawn: the runtime, or none.</param>
    /// <param name="audio">Where the drawn sounds play: the game's audio, or none.</param>
    /// <param name="pacing">Start Early's pacing (<see cref="StartEarlyPacing"/>); the defaults if none.</param>
    public BattleDrawing(Battle battle, BattleRecorder recorder, ICombatHost? host, ISoundOutput? audio, StartEarlyPacing? pacing = null)
    {
        Battle = battle;
        Recorder = recorder;
        _host = host;
        _audio = audio;
        // What Battle.Begin cued, the bodies made: drawn at once, before the first tick.
        var first = recorder.Sample(battle, BattleStep.Ran);
        _composer = new BattleComposer(first, () => Battle.WaitsOnPlayer, pacing);
        Director = new BattleDirector(battle) { Tuning = battle.CombatCamera.Tuning };
        _composer.Framing = Director.Framing;
        Draw(first);
    }

    /// <summary>
    /// Begins a battle drawn from its recording: <paramref name="begin"/> begins it with the recorder as its host, and the bodies' sounds go
    /// through the recorder from <paramref name="arena"/>'s keys (<see cref="AudioKeys.Output"/>, put back by <see cref="End"/>).
    /// </summary>
    public static BattleDrawing Begin(ZoneEngine arena, ICombatHost? host, Func<ICombatHost, Battle> begin)
    {
        var audio = arena.Keys.Output;
        var recorder = new BattleRecorder(audio) { Keys = arena.Keys };
        arena.Keys.Output = recorder;
        var battle = begin(recorder);
        battle.Host = recorder;
        return new BattleDrawing(battle, recorder, host, audio) { Arena = arena };
    }

    /// <summary>The battle has gone: the arena's bodies' sounds go to the game's audio again.</summary>
    public void End()
    {
        if (Arena is { } arena && arena.Keys.Output == Recorder && _audio is not null)
            arena.Keys.Output = _audio;
    }

    private ZoneEngine? Arena { get; init; }

    public Battle Battle { get; }

    public BattleRecorder Recorder { get; }

    /// <summary>What schedules and composes the battle's actions as they're drawn.</summary>
    public BattleComposer Composer => _composer;

    /// <summary>The recording cut into actions, with where the drawing has each.</summary>
    public BattleActions Actions => _composer.Actions;

    /// <summary>
    /// What the views' particle head hands out beyond the original's 16 emitters and 384 particles while a battle is drawn under Start
    /// Early (<see cref="Particles.ParticleHead.Room"/>), where a spell's casts at several targets are drawn at once with every emitter
    /// the original gives each. Twice what the worst the user set out needs: eight Fire Elementals idling, each a fire of its own, while
    /// two casts of Dispel Naming land on eight targets together, 58 emitters and 1,660 particles at most (the user's, Nov 11;
    /// SpellVisualTests holds it).
    /// </summary>
    public static readonly Particles.ParticleRoom ParticleRoom = new(116, 3320);

    /// <summary>How its turns are drawn (<see cref="Battle.Turns"/>).</summary>
    public CombatTurns Turns
    {
        get => Battle.Turns;
        set => Battle.Turns = value;
    }

    /// <summary>The frame drawn now, which the views draw: the battle's own under Original, composed of its actions under Start Early.</summary>
    public BattleFrame Frame { get; private set; } = null!;

    /// <summary>The drawn ticks so far: the session's ticks of the battle.</summary>
    public int Drawn => _composer.Drawn;

    /// <summary>Called with each frame the battle records, as it's recorded.</summary>
    public Action<BattleFrame>? Recorded { get; set; }

    /// <summary>How many ticks the battle is ahead of the slowest part of the drawing.</summary>
    public int Ahead => _composer.Ahead;

    /// <summary>Whether the drawing has caught up with the battle: every action and every body drawn to its present.</summary>
    public bool CaughtUp => _composer.CaughtUp;

    /// <summary>The camera as it's drawn, which the arena (its weather and sounds) and the views go by.</summary>
    public FollowCamera Camera { get; } = new(default, System.Numerics.Vector2.UnitY);

    /// <summary>
    /// Start Early's director, which films the drawing under Start Early (<see cref="BattleDirector"/>) and answers the composer's shot
    /// question (<see cref="BattleComposer.Framing"/>). Under Original the camera is the battle's.
    /// </summary>
    public BattleDirector Director { get; }

    /// <summary>
    /// Whether the director's camera is handed to the battle in a turn the player plays under Start Early, so the stick reads what the
    /// player sees (<see cref="CombatCamera.Hand"/>). Only a test comparing the rules with the same stick read against the original's turns it off.
    /// </summary>
    public bool HandCamera { get; set; } = true;

    /// <summary>The enhanced camera shown, for F3: the director's, where the battle is drawn from its recording.</summary>
    public BattleCamera? Enhanced => FromRecording ? Director.Camera : null;

    /// <summary>
    /// Whether the battle is drawn from its recording (<see cref="Battle.FromRecording"/>): under Start Early, its actions overlapping; and
    /// under Camera: Enhanced with the original turns, each action drawn as the one before ends, a tick drawn for a
    /// tick recorded (<see cref="BattleComposer.Overlaps"/>), so the director films the original turns from a whole timeline.
    /// </summary>
    public bool FromRecording => Battle.FromRecording;

    /// <summary>
    /// How long a tick may step the battle ahead under Start Early; none for no limit but <see cref="TicksAhead"/>. Asked after each
    /// tick it's stepped (<see cref="TickBudget"/>).
    /// </summary>
    public TimeSpan? Budget { get; set; } = TimeSpan.FromMilliseconds(3);

    /// <summary>
    /// What the last drawn tick's budgets came to: where running ahead and the composer's searches were cut short, which in play is the
    /// clock's doing (<see cref="DrawnBudgets.ByClock"/>). A recording keeps it on the tape, and the replay's ticks are handed it back.
    /// </summary>
    public DrawnBudgets Spent { get; private set; }

    /// <summary>How many ticks a tick may step the battle ahead under Start Early, at most.</summary>
    public int TicksAhead { get; set; } = 600;

    /// <summary>How many frames the battle may be ahead of the drawing.</summary>
    public int MaxAhead { get; set; } = 60 * 60 * 5;

    /// <summary>The longest a drawn tick has taken to schedule and compose under Start Early, stepping the battle aside.</summary>
    public TimeSpan SlowestCompose { get; private set; }

    /// <summary>Whether an action drawn now is an AI's walk (state 5), which A only fast-forwards under Start Early.</summary>
    public bool Walking => _composer.Walking;

    /// <summary>
    /// One tick of the drawing: the battle steps as the setting says, and the next frame is drawn, then the arena's music hold, map sounds
    /// and weather step at the drawing's pace by its camera. Returns the drawn frame's step, but its end only once the drawing has caught
    /// up with the battle.
    /// </summary>
    /// <param name="skyDrawn">Whether the arena's sky is drawn, for its weather.</param>
    /// <param name="readInput">The player's controls, read only in a turn the player plays.</param>
    /// <param name="taped">
    /// A replay's: what the tick's budgets came to as played, which cut the work short where the clock did then. None in play, where
    /// <see cref="Budget"/> and <see cref="BattleComposer.SearchBudget"/> are counted on the clock.
    /// </param>
    public BattleStep Tick(ZoneEngine arena, bool skyDrawn, Func<PlayerInput>? readInput, DrawnBudgets? taped = null)
    {
        BattleStep step;
        var whole = WallTimes.Start();
        Spent = default;
        Director.Tuning = Battle.CombatCamera.Tuning;
        _composer.Overlaps = Turns == CombatTurns.StartEarly;
        _arena = arena;
        if (!FromRecording && CaughtUp)
        {
            // Drawn as it's made, as the battle has always been.
            var frame = Step(arena, readInput, live: false);
            _composer.Settle(frame);
            Draw(frame);
            step = frame.Step;
        }
        else
        {
            if (_aimHeld)
                _aimHeld = AimHolds();
            TickBudget? ahead = null;
            if (FromRecording && !Battle.WaitsOnPlayer)
            {
                ahead = taped is { } played ? TickBudget.Taped(played.Ahead) : TickBudget.Timed(Budget);
                var ran = WallTimes.Start();
                RunAhead(arena, ahead);
                WallTimes.Stop(WallTimes.Part.Rules, ran);
            }
            else if (!_heldAsTicked && (CaughtUp || FromRecording && _composer.AtPresent && !_aimHeld))
            {
                // The battle waits on the player: it steps with the drawing once the drawing has caught up, or under Start Early once
                // the player's turn is drawn up to the present and its aim isn't held (Start Early). Not on the drawn tick after a
                // hold, which had no press: the player gets a tick to press first, as Original gave them one after the aim began, or
                // the battle ran a tick behind Original's from every hold (the rats, A pressed through every hold).
                var ran = WallTimes.Start();
                Step(arena, readInput, live: true);
                WallTimes.Stop(WallTimes.Part.Rules, ran);
                _aimHeld = AimHolds();
            }
            _composer.Looking = FromRecording && !Battle.WaitsOnPlayer && !SceneFacts.Decided(Battle)
                && _composer.Actions.Last - _composer.Slowest() < MaxAhead;
            var clock = Stopwatch.StartNew();
            var search = taped is { } searched ? TickBudget.Taped(searched.Search)
                : _composer.SearchChecks is { } checks ? TickBudget.Taped(checks) : TickBudget.Timed(_composer.SearchBudget);
            var composed = WallTimes.Start();
            var next = _composer.Next(search);
            WallTimes.Stop(WallTimes.Part.Compose, composed);
            Spent = new DrawnBudgets(ahead?.SpentAt ?? 0, search.SpentAt, ahead?.ByClock == true || search.ByClock);
            var directed = WallTimes.Start();
            Direct(next);
            WallTimes.Stop(WallTimes.Part.Camera, directed);
            SlowestCompose = clock.Elapsed > SlowestCompose ? clock.Elapsed : SlowestCompose;
            Draw(next);
            if (_aimHeld)
                _aimHeld = AimHolds();
            _heldAsTicked = _aimHeld;
            step = Frame.Step switch
            {
                BattleStep.Ended when !CaughtUp => BattleStep.Ran,
                // A pause is returned once, as its tick is drawn.
                BattleStep.Paused when !CaughtUp || _stepped == Frame.Tick => BattleStep.Ran,
                var s => s,
            };
            _stepped = Frame.Tick;
        }
        // Bgm.Update, ProcessAudioBubbles and the weather, as the zone engine draws the arena.
        arena.Audio.HoldMusic = Frame.MusicHeld;
        arena.StepSounds(Camera.Aim);
        arena.StepWeather(skyDrawn, arena.Precipitation, Frame.FogLifted);
        WallTimes.EndTick(whole);
        return step;
    }

    private ZoneEngine? _arena;

    /// <summary>Steps the battle ahead without drawing, till it waits on the player or the tick's budget is spent.</summary>
    private void RunAhead(ZoneEngine arena, TickBudget budget)
    {
        for (var n = 0; n < TicksAhead && _composer.Actions.Last - _composer.Slowest() < MaxAhead && !Battle.WaitsOnPlayer; n++)
        {
            Step(arena, readInput: null, live: false);
            if (budget.Spent())
                break;
        }
    }

    /// <param name="live">
    /// Whether the battle steps with the drawing, waiting on the player: under Start Early, in a turn the player plays drawn on the present,
    /// the director's camera is handed to it, so the stick reads what the player sees.
    /// </param>
    private BattleFrame Step(ZoneEngine arena, Func<PlayerInput>? readInput, bool live)
    {
        // Not only while the composer has the turn open: the battle's first turn, which is the composer's first action, is never
        // opened, and its stick would read the original's camera, which isn't drawn.
        Battle.CombatCamera.Hand(live && HandCamera && FromRecording ? Director.Camera : null);
        Recorder.BeginTick();
        var step = Battle.Tick(arena, readInput);
        var frame = Recorder.Sample(Battle, step);
        _composer.Record(frame);
        Recorded?.Invoke(frame);
        return frame;
    }

    /// <summary>
    /// Whether the battle takes the player's presses now: the drawing has caught up with it, or under Start Early the player's turn is
    /// drawn up to the present (<see cref="BattleComposer.AtPresent"/>), though earlier actions may still draw behind it, and its aim
    /// isn't held (<see cref="AimHeld"/>).
    /// </summary>
    public bool TakesPresses => CaughtUp || FromRecording && _composer.AtPresent && !_aimHeld;

    /// <summary>
    /// Whether the player's aim is held (Start Early): in a turn opened early, the battle is aiming (an attack, a throw, a spell or its
    /// area) while a body it could pick is still drawn behind, in an earlier action's part, somewhere other than where the battle has it
    /// (<see cref="Holds"/>). The battle is stepped no further and takes no press till they're drawn out, or A fast-forwards them; it
    /// was stepped the tick after the press that began the aim, as Original steps it before the next press could come, so its ticks
    /// are Original's; once it ends, the battle waits a drawn tick for a press before it's stepped again.
    /// </summary>
    public bool AimHeld => _aimHeld;

    private bool _aimHeld;

    /// <summary>Whether the aim was held as the last drawn tick ended, so no press has come since.</summary>
    private bool _heldAsTicked;

    /// <summary>
    /// The bodies the player's aim could pick now, while it's aimed (Start Early): an attack's, a throw's or a spell's candidates (a
    /// bow's or a thrown weapon's free cursor selects only set A's, <see cref="Battle.TargetsA"/>), and for a placed area every body on
    /// the field but the freed, since its centre takes whoever stands about it and Teleportation's must land clear of them all; none
    /// outside an aim.
    /// </summary>
    public IEnumerable<Combatant> Pickable()
    {
        var battle = Battle;
        var set = battle.State switch
        {
            CombatState.TargetAttack or CombatState.TargetThrown => battle.TargetsA,
            CombatState.TargetSpell => battle.TargetsB,
            _ => null,
        };
        if (set is not null)
        {
            for (var slot = 0; slot < battle.Slots.Count; slot++)
            {
                if (set.IsCandidate(slot) && battle.Slots[slot] is { } c)
                    yield return c;
            }
        }
        else if (battle.State == CombatState.PlaceArea)
        {
            // A freed body, fading where it fell or fled, stands still: drawn behind, it's where it is, and its fade isn't held for.
            foreach (var c in battle.Combatants)
            {
                if (c.OnField && !c.Freed)
                    yield return c;
            }
        }
    }

    /// <summary>Whether the aim is to be held: under Start Early, in the player's turn drawn on the present, a body it could pick holds it.</summary>
    private bool AimHolds() =>
        FromRecording && _composer.Live is not null && Pickable().Any(Holds);

    /// <summary>
    /// Whether a body the aim could pick holds it: still drawn in an earlier action (<see cref="BattleComposer.Free"/>), and not where
    /// the battle has it on every tick left to draw (<see cref="BattleComposer.StaysPut"/>). A body that only animates where it stands,
    /// its swing played out, a reaction, or a fallen enemy's pause before its fade, is aimed at as it's seen, so it holds nothing (the
    /// user's bow aimed past a Giant Bat's fall, Dec 12: held till the bat began to fade).
    /// </summary>
    private bool Holds(Combatant c) => !_composer.Free(c) && !_composer.StaysPut(c);

    /// <summary>How many presses have skipped or fast-forwarded the drawing (<see cref="Press"/>): what moves a drawn tick the timeline gave.</summary>
    public int Skips { get; private set; }

    /// <summary>
    /// Whether Start brings up the short pause (<see cref="GameSession.ShortPause"/>) rather than the pause menu from a turn: what's drawn
    /// isn't a turn the player holds, decided by the drawing, not by how far the battle has run (the drawing is behind it, or the battle
    /// isn't in a turn it would pause, <see cref="Battle.TurnPausable"/>), and Start isn't dead there (<see cref="Battle.StartDead"/>, which
    /// counts only where the battle is drawn as it stands). The rules never see it, stepped live or drawn from the recording, so the fight
    /// goes on tick for tick as with no press (the user's fix of 1.0's state 27, Dec 6).
    /// </summary>
    public bool PausesShort => !TakesPresses || !Battle.TurnPausable && !Battle.StartDead;

    /// <summary>
    /// A press, as the setting has it: Start on the player's turn drawn on the present goes to the battle, the drawing behind it drawn to
    /// its end first (the Party tab reads the live sheets), and elsewhere does nothing here (<see cref="PausesShort"/>); the rest go to the
    /// battle while it takes presses (<see cref="TakesPresses"/>). Otherwise,
    /// under Start Early, A skips what holds the player: while the aim is held, the actions drawing what it could pick are fast-forwarded
    /// to the ends of those parts (<see cref="AimHeld"/>); while the player's turn waits to open, whatever holds it
    /// (<see cref="BattleComposer.SkipHold"/>); else, in an AI's walk, the walks drawing go to their ends
    /// (<see cref="BattleComposer.SkipWalks"/>). The rest wait.
    /// </summary>
    public bool Press(MenuAction action)
    {
        if (action == MenuAction.Start)
        {
            // Start on the player's turn drawn on the present opens the pause menu from the turn; under Start Early, earlier actions still
            // drawing behind it are drawn to their ends first, so the Party tab's sheets are those drawn. Elsewhere it's the short pause's
            // (PausesShort), which the session brings up before the press gets here.
            if (!TakesPresses || !Battle.TurnPausable)
                return false;
            if (!CaughtUp)
            {
                Skips++;
                FastForward();
                _aimHeld = false;
            }
            return Battle.Press(action);
        }
        if (action == MenuAction.Accept && !FromRecording && CaughtUp && Battle.WalkSkippable)
        {
            // Stepped live, A in a walk (Combat.InputMoving) skips the drawing as it does drawn from the recording: the rules play the
            // walk in full, undrawn, and the drawing goes to its end (the user, Dec 6, fixing the original's skip).
            Skips++;
            SkipWalks();
            return true;
        }
        if (TakesPresses)
            return Battle.Press(action);
        if (action != MenuAction.Accept || !FromRecording)
            return false;
        if (_aimHeld)
        {
            Skips++;
            _composer.Release(Pickable().Where(Holds).ToList());
            _aimHeld = AimHolds();
            return true;
        }
        if (_composer.Pending is not null && _composer.SkipHold())
        {
            Skips++;
            return true;
        }
        if (Walking)
        {
            Skips++;
            SkipWalks();
            return true;
        }
        return false;
    }

    /// <summary>
    /// A in a walk: the walks drawing go to their ends (<see cref="BattleComposer.SkipWalks"/>). Under the original turns, drawn one
    /// action after another, the battle is first run on till the walk drawn has ended in the recording, so A skips the whole walk however
    /// far the battle had run ahead, stepped live or not. Under Start Early the walks go as far as the battle has run.
    /// </summary>
    private void SkipWalks()
    {
        if (Turns == CombatTurns.Original && _arena is { } arena)
        {
            for (var n = 0; n < MaxAhead && _composer.Actions[_composer.Actions.Last].Walking && !Battle.WaitsOnPlayer; n++)
                Step(arena, readInput: null, live: false);
        }
        _composer.SkipWalks();
    }

    /// <summary>
    /// Draws every action to the battle's present at once: the one-offs go to the host, so the views come and go as they would have, but
    /// the sounds and emitters don't start (a sound's stop still goes through).
    /// </summary>
    public void FastForward()
    {
        if (CaughtUp)
            return;
        var frame = _composer.FastForward();
        Direct(frame);
        Draw(frame);
        _aimHeld = false;
    }


    /// <summary>Whether a frame draws a body.</summary>
    private static bool Draws(BattleFrame frame, Combatant body)
    {
        foreach (var b in frame.Bodies)
        {
            if (b.Combatant == body)
                return true;
        }
        return false;
    }

    /// <summary>Drawn from the recording, the director films a frame composed: its camera is the director's.</summary>
    private void Direct(BattleFrame frame)
    {
        if (!FromRecording)
            return;
        var cuts = Director.Camera.Cuts;
        frame.Camera = Director.Step(_composer, frame);
        if (Director.Camera.Cuts != cuts)
            Camera.Cut();
    }

    /// <summary>
    /// The goings kept from the host, each of a body the frame still draws: one a jump of its timeline carried past its leaving, fading
    /// out where it was last drawn (<see cref="BattleComposer.Departing"/>).
    /// </summary>
    private readonly List<CombatantGone> _going = [];

    private void Draw(BattleFrame frame)
    {
        Frame = frame;
        foreach (var cue in frame.Cues)
        {
            // A body's going is the host's once it's drawn no more: the runtime frees the body's view on it, so one handed over as the
            // jump landed took the body off the screen whole, the fade the composer drew for it never seen (the user's bear, Dec 4).
            if (cue is CombatantGone gone && Draws(frame, gone.Combatant))
                _going.Add(gone);
            else
                _host?.Cue(cue);
        }
        for (var i = 0; i < _going.Count; i++)
        {
            if (Draws(frame, _going[i].Combatant))
                continue;
            _host?.Cue(_going[i]);
            _going.RemoveAt(i--);
        }
        Camera.Position = frame.Camera.Position;
        Camera.Aim = frame.Camera.Aim;
        Camera.LookXZ = frame.Camera.LookXZ;
        // What a fast-forward passed over first: a sound already started still stops, but none starts.
        Play(frame.SkippedSounds, heard: false);
        Play(frame.Sounds, heard: true);
    }

    /// <summary>
    /// A body's sound's volume and pan as heard from the drawn camera rather than the battle's at the sound's tick, under Start Early: its
    /// volume scaled by how much louder or quieter the body is from there (<see cref="AudioKeys.VolumeAndPan"/>), its pan from there.
    /// Under Original the two cameras are one, and the recorded levels play.
    /// </summary>
    private (byte Volume, byte Pan) Heard(byte volume, byte pan, SoundPlace? place)
    {
        if (!FromRecording || place is not { } p)
            return (volume, pan);
        var (was, _) = AudioKeys.VolumeAndPan(p.At, p.Eye, p.Aim);
        var (now, panNow) = AudioKeys.VolumeAndPan(p.At, Camera.Position, Camera.Aim);
        if (was == 0)
            return (volume, panNow);
        return ((byte)Math.Clamp((int)MathF.Round(volume * (float)now / was), 0, 255), panNow);
    }

    /// <summary>The bodies' sounds of a frame drawn, each handle the recorder gave mapped to the one the audio gave.</summary>
    private void Play(IReadOnlyList<SoundCall> calls, bool heard)
    {
        if (_audio is not { } audio)
            return;
        foreach (var call in calls)
        {
            switch (call)
            {
                case SoundCall.Start start when heard:
                    if (_playing.Count > 64)
                        Prune(audio);
                    var (volume, pan) = Heard(start.Volume, start.Pan, start.Place);
                    _playing[start.Handle] = audio.Start(start.Sequence, volume, pan, start.Loop, start.DurationMs);
                    break;
                case SoundCall.Set set when heard && _playing.TryGetValue(set.Handle, out var h):
                    var (setVolume, setPan) = Heard(set.Volume, set.Pan, set.Place);
                    audio.Set(h, setVolume, setPan);
                    break;
                case SoundCall.Duration d when _playing.TryGetValue(d.Handle, out var h):
                    audio.SetDuration(h, d.Ms);
                    break;
                case SoundCall.Stop stop when _playing.Remove(stop.Handle, out var h):
                    audio.Stop(h);
                    break;
                case SoundCall.Play play when heard:
                    audio.Play(play.Sound);
                    break;
            }
        }
    }

    /// <summary>Forgets the sounds that have played out.</summary>
    private void Prune(ISoundOutput audio)
    {
        foreach (var (mine, theirs) in _playing.ToList())
        {
            if (!audio.IsPlaying(theirs))
                _playing.Remove(mine);
        }
    }
}
