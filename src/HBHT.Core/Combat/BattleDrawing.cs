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
            TickBudget? ahead = null;
            if (FromRecording && !Battle.WaitsOnPlayer)
            {
                ahead = taped is { } played ? TickBudget.Taped(played.Ahead) : TickBudget.Timed(Budget);
                var ran = WallTimes.Start();
                RunAhead(arena, ahead);
                WallTimes.Stop(WallTimes.Part.Rules, ran);
            }
            else if (!_pressedAside && (CaughtUp || FromRecording && _composer.AtPresent))
            {
                // The battle waits on the player: it steps with the drawing once the drawing has caught up, or under Start Early once
                // the player's turn is drawn up to the present. Not on a drawn tick whose A the drawing took (Press), which the battle
                // never saw: the player presses again on the next, as Original's would have on this one, so the battle's ticks stay
                // Original's.
                var ran = WallTimes.Start();
                Step(arena, readInput, live: true);
                WallTimes.Stop(WallTimes.Part.Rules, ran);
                HurryAim();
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
            step = Frame.Step switch
            {
                BattleStep.Ended when !CaughtUp => BattleStep.Ran,
                // A pause is returned once, as its tick is drawn.
                BattleStep.Paused when !CaughtUp || _stepped == Frame.Tick => BattleStep.Ran,
                var s => s,
            };
            _stepped = Frame.Tick;
        }
        _pressedAside = false;
        Battle.Arrive(Arriving());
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
    /// drawn up to the present (<see cref="BattleComposer.AtPresent"/>), though earlier actions may still draw behind it.
    /// </summary>
    public bool TakesPresses => CaughtUp || FromRecording && _composer.AtPresent;

    /// <summary>Whether the drawing took this drawn tick's A for itself (<see cref="Press"/>), so the battle isn't stepped on it.</summary>
    private bool _pressedAside;

    /// <summary>
    /// The bodies the player's aim could pick now, while it's aimed (Start Early): an attack's, a throw's or a spell's candidates (a
    /// bow's or a thrown weapon's free cursor selects only set A's, <see cref="Battle.TargetsA"/>), and for a placed area every body on
    /// the field, not freed, within the farthest its centre can go and its radius reach (<see cref="InAreaReach"/>), since it takes
    /// whoever stands about its centre and Teleportation's must land clear of them all; none outside an aim.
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
        else if (battle.State == CombatState.PlaceArea && battle.Current is { } caster && caster.CurrentSpell(battle) is { } source)
        {
            // A freed body, fading where it fell or fled, stands still: drawn behind, it's where it is, and its fade isn't waited for.
            foreach (var c in battle.Combatants)
            {
                if (c.OnField && !c.Freed && InAreaReach(caster, source, c))
                    yield return c;
            }
        }
    }

    /// <summary>
    /// Whether a placed area could take a body: within the spell's range times its level of the caster, as far as its centre goes
    /// (<see cref="Battle.AreaAim"/>), and the area's radius and the body's own beyond.
    /// </summary>
    private bool InAreaReach(Combatant caster, Magic.SpellSource source, Combatant c)
    {
        var level = Magic.Casting.Level(caster.Sheet, source);
        var reach = source.Spell.Range * level + Magic.Casting.Radius(source.Spell, level) + c.Body.Sphere.Radius;
        return System.Numerics.Vector2.Distance(c.Cell, caster.Cell) <= reach;
    }

    /// <summary>
    /// Whether a body is drawn somewhere other than where the battle has it, with drawing left to bring it there: still in an earlier
    /// action (<see cref="BattleComposer.Free"/>), and not where the battle has it on every tick left to draw of it
    /// (<see cref="BattleComposer.StaysPut"/>). A body that only animates where it stands, its swing played out, a reaction, or a fallen
    /// enemy's pause before its fade, is aimed at as it's seen.
    /// </summary>
    private bool DrawnAway(Combatant c) => !_composer.Free(c) && !_composer.StaysPut(c);

    /// <summary>
    /// What the battle is told the drawing still brings on (<see cref="Battle.Arriving"/>): under Start Early, in a turn the player plays
    /// drawn on the present, every body on the field drawn away; none otherwise.
    /// </summary>
    private IEnumerable<Combatant> Arriving()
    {
        if (!FromRecording || _composer.Live is null)
            yield break;
        foreach (var c in Battle.Combatants)
        {
            if (c.OnField && !c.Freed && DrawnAway(c))
                yield return c;
        }
    }

    /// <summary>
    /// As an attack's, a spell's or a placed area's aim plays (Start Early), every body it could pick that's still drawn away is brought
    /// on at once (<see cref="BattleComposer.Release"/>), so what the aim reads is what's drawn: an area's circle takes whoever's drawn in
    /// it, and a stepped cursor never lands on a body drawn elsewhere (the user's, Dec 12). A bow's or a thrown weapon's free cursor
    /// isn't hurried: it moves while the walks draw on, past what's still arriving (<see cref="Battle.Arriving"/>), and A hurries them
    /// (<see cref="Press"/>). A body coming on from farther than an area reaches draws on.
    /// </summary>
    private void HurryAim()
    {
        if (!FromRecording || _composer.Live is null || Battle.State is not (CombatState.TargetAttack or CombatState.TargetSpell or CombatState.PlaceArea))
            return;
        var away = Pickable().Where(DrawnAway).ToList();
        if (away.Count == 0)
            return;
        Hurried++;
        _composer.Release(away);
    }

    /// <summary>How many times an aim, as it played, had what it could pick brought on (<see cref="HurryAim"/>), or A hurried a free cursor's.</summary>
    public int Hurried { get; private set; }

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
    /// battle while it takes presses (<see cref="TakesPresses"/>), but A in a free cursor's aim with nothing selected, which hurries the
    /// candidates still drawn walking instead (<see cref="HurryAim"/>). Otherwise,
    /// under Start Early, A skips what holds the player: while the player's turn waits to open, whatever holds it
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
        {
            // A free cursor with nothing selected: A hurries the candidates still drawn walking, and the battle never sees it, so it
            // isn't stepped on this drawn tick. As they're drawn arriving, the one under the reticle is selected (Battle.Arrive).
            if (action == MenuAction.Accept && FromRecording && Battle.State == CombatState.TargetThrown && Battle.TargetsA.Selected == 0
                && Pickable().Where(c => Battle.Arriving.Contains(c)).ToList() is { Count: > 0 } coming)
            {
                Skips++;
                Hurried++;
                _composer.Release(coming);
                _pressedAside = true;
                Battle.Arrive(Arriving());
                return true;
            }
            return Battle.Press(action);
        }
        if (action != MenuAction.Accept || !FromRecording)
            return false;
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
