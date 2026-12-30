using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>The shot that another dissolves in from, while it does.</summary>
/// <param name="Shot">Which of the cinematic's it is, from 0.</param>
/// <param name="Time">The time its scene is posed at.</param>
/// <param name="Seen">How much of the picture is still its, from 1, all of it, to 0: a tick before the dissolve it would be 1, and a tick after, 0.</param>
public readonly record struct CinematicLeaving(int Shot, int Time, float Seen);

/// <summary>
/// Plays a cinematic (game mode 0xE, <c>Cinematic.Tick</c>, <c>0x80053934</c> in 1.0): its shots in order, each its
/// scene's animation through the scene's own camera, with its captions and fades, until the last ends or B or Start
/// skips the rest. The runtime draws what <see cref="Step"/> leaves, and carries out the end.
/// </summary>
/// <remarks>
/// <para>
/// The original steps it by the frame's ticks, uncapped; the port steps it a tick at a time, so it plays at 60 frames a
/// second, the most the original's can. A shot starts with its scene's clock at 1 and steps before it draws, so its
/// first picture is time 2, and it draws while the time it would step to is under the animation's length − 1
/// (<c>0x80053a28</c>), so the last is length − 2. The tick that fails draws nothing and frees the shot, and the next
/// starts the next shot and draws it: a tick between shots with the picture held. After the last shot, or a skip, two
/// more ticks pass undrawn before the end (<c>Cinematic.EndCase</c>, <c>0x80053c20</c>).
/// </para>
/// <para>
/// Captions and fades run on the drawn ticks alone, on clocks from each shot's start (<see cref="CinematicShot"/>'s
/// times are already doubled into ticks). One caption shows at a time, for its length from the tick it falls due
/// (<c>Cinematic.ReadCaption</c>, <c>0x80054a90</c>; <c>DrawCaption</c>, <c>0x80054784</c>), with no fade. A shot without
/// captions leaves the last list's state as it was. Fades (<c>Cinematic.StepFades</c>, <c>0x800541f0</c>) carry their
/// colour across shots.
/// </para>
/// <para>
/// A mod's shot may dissolve in from the one before it (<see cref="CinematicShot.Dissolve"/>, docs/systems/cinematics.md#dissolves): it starts while that has as many pictures left, both are drawn, and there's no tick between
/// them that isn't. What either has to say or to fade is due by its own clock all the while.
/// </para>
/// </remarks>
public sealed class CinematicPlayer
{
    private enum State { Playing, Stopping, Ending, Ended }

    private readonly CinematicRecord _cinematic;
    private readonly string _leader;
    private State _state;
    private bool _startPending = true;
    private int _next;

    // How long each shot dissolves in over, how much of the one that's on has been, and whether the last one's music goes with it.
    private readonly IReadOnlyList<int> _dissolves;
    private int _dissolved;
    private bool _musicLeaves;

    // The captions (Cinematic.Captions, 0x800e09c0): the list being read, with that of a shot that's being dissolved from, and the caption showing with the ticks it has left.
    private CaptionList? _captions, _captionsLeaving;
    private int _captionLeft;
    private string? _caption;
    private (int Shot, int At) _captionPlace, _fadePlace;

    // The fades (0x800e09a8 on): the shot's, with those of one that's being dissolved from, the overlay's colour, how long it stays, its progress
    // and its rate a tick.
    private FadeList? _fades, _fadesLeaving;
    private int _fadeLeft;
    private float _fadeProgress, _fadeRate;
    private byte _r, _g, _b;

    /// <summary>Whether the Theatre plays a cinematic again: one with a title, once it has been seen.</summary>
    public static bool InTheatre(CinematicRecord cinematic, Func<RecordId, bool> isSet) => cinematic.Name is not null && isSet(cinematic.Done);

    /// <param name="leader">The party leader's name, which the captions say in place of Alaron's.</param>
    public CinematicPlayer(CinematicRecord cinematic, string leader)
    {
        _cinematic = cinematic;
        _leader = leader;
        _dissolves = CinematicShot.Dissolves(cinematic.Shots);
    }

    public CinematicRecord Cinematic => _cinematic;

    /// <summary>The shot showing, or null between shots and after the last.</summary>
    public CinematicShot? Shot { get; private set; }

    /// <summary>Which shot it is, from 0.</summary>
    public int ShotIndex => _next - 1;

    /// <summary>Whether this tick started <see cref="Shot"/>, so its scene is loaded.</summary>
    public bool ShotStarted { get; private set; }

    /// <summary>Whether this tick drew a picture; when it didn't, the last one stays.</summary>
    public bool Drew { get; private set; }

    /// <summary>The shot's scene's time, from 1, which its animation is posed at.</summary>
    public int Time { get; private set; }

    /// <summary>The shot that <see cref="Shot"/> is dissolving in from, or null while there's only one.</summary>
    public CinematicLeaving? Leaving { get; private set; }

    /// <summary>How much of the picture is still the game's as it was, from 1 to 0, while the first shot dissolves in from it. 0 for all the rest.</summary>
    public float GameSeen { get; private set; }

    /// <summary>
    /// The sequence that sounds as this tick leaves it, or null for silence: the shot's own, or the one before's where the shot goes on
    /// with it (<see cref="CinematicShot.MusicGoesOn"/>), which plays on through the undrawn tick between them.
    /// </summary>
    public RecordId? Music { get; private set; }

    /// <summary>Whether <see cref="Music"/> starts from its beginning on this tick, though the same sequence may have been playing.</summary>
    public bool MusicStarted { get; private set; }

    /// <summary>The caption the last picture showed, with the leader's name in it, or null.</summary>
    public string? Caption { get; private set; }

    /// <summary>Which caption that is, by its shot and its place in the shot's list, or null with none. It may be an earlier shot's.</summary>
    public (int Shot, int At)? CaptionPlace => Caption is null ? null : _captionPlace;

    /// <summary>The fade's colour over everything, captions too; its alpha is 0 when nothing fades.</summary>
    public Rgba Fade { get; private set; }

    /// <summary>Which fade that is, from its start until it stops being drawn, by its shot and its place in the shot's list, or null with none. It may be an earlier shot's.</summary>
    public (int Shot, int At)? FadePlace { get; private set; }

    /// <summary>Whether it has ended, so its done flag is set and the game goes on.</summary>
    public bool Ended => _state == State.Ended;

    /// <summary>Whether it's still playing, and so can be skipped (<see cref="Skip"/>).</summary>
    public bool Skippable => _state == State.Playing;

    /// <summary>Whether B or the short pause's Skip has skipped the rest.</summary>
    public bool Skipped { get; private set; }

    /// <summary>
    /// B or Start in 1.0 (<c>Cinematic.ReadInput</c>, <c>0x80053d18</c>): the rest is skipped. In the port B does it, and the short pause's
    /// Skip, which Start brings up (<see cref="GameSession.ShortPause"/>).
    /// </summary>
    public void Skip()
    {
        if (_state != State.Playing)
            return;
        _state = State.Stopping;
        Skipped = true;
    }

    /// <summary>One 60 Hz tick.</summary>
    public void Step()
    {
        ShotStarted = Drew = MusicStarted = false;
        switch (_state)
        {
            case State.Playing:
                LeaveDissolved();
                if (_startPending)
                {
                    _startPending = false;
                    StartShot();
                }
                else if (Shot is { } last && Leaving is null && _next < _cinematic.Shots.Count && _dissolves[_next] > 0 && last.Length - 2 - Time == _dissolves[_next])
                {
                    StartShot();
                }
                if (Shot is { } shot)
                {
                    if (Time + 1 < shot.Length - 1)
                        Draw(shot);
                    else
                    {
                        // Cinematic.FreeShot (0x80053ad8) frees its music with it; the port keeps what the next goes on with.
                        Shot = null;
                        _startPending = true;
                        if (!CinematicMusic.GoesOnInto(_cinematic.Shots, _next))
                            StopMusic();
                    }
                }
                break;
            case State.Stopping:
                Shot = null;
                Leaving = null;
                GameSeen = 0;
                StopMusic();
                _state = State.Ending;
                break;
            case State.Ending:
                _state = State.Ended;
                break;
        }
    }

    /// <summary>The next shot, from its scene's first tick (<c>Cinematic.StartShot</c>, <c>0x80053e4c</c>), or the end.</summary>
    private void StartShot()
    {
        if (_next >= _cinematic.Shots.Count)
        {
            _state = State.Stopping;
            return;
        }
        // One that's still on is dissolved from, with what it has still to say and to fade.
        if (Shot is not null)
        {
            Leaving = new CinematicLeaving(ShotIndex, Time, 1);
            _fadesLeaving = _fades;
        }
        if (!CinematicMusic.GoesOnInto(_cinematic.Shots, _next))
        {
            var music = _cinematic.Shots[_next].Music;
            MusicStarted = music is not null;
            // With none of its own, the last one's is heard till that's gone.
            _musicLeaves = music is null && Leaving is not null;
            if (!_musicLeaves)
                Music = music;
        }
        Shot = _cinematic.Shots[_next++];
        ShotStarted = true;
        Time = 1;
        _dissolved = 0;
        // A shot's list, from its first caption, with the clock at 0 (Cinematic.SelectCaptions, 0x80054ca0).
        if (Shot.Captions.Count > 0)
        {
            _captionsLeaving = Leaving is null ? null : _captions;
            _captions = new CaptionList(Shot.Captions, ShotIndex);
        }
        // Cinematic.StartShotFades (0x800541d4): the clock starts again and the shot's own entries are read.
        _fades = new FadeList(Shot.Fades, ShotIndex);
    }

    /// <summary>Once a shot that's being dissolved from has drawn its last picture, it's gone.</summary>
    private void LeaveDissolved()
    {
        if (Leaving is not { } leaving || leaving.Time < _cinematic.Shots[leaving.Shot].Length - 2)
            return;
        Leaving = null;
        (_captionsLeaving, _fadesLeaving) = (null, null);
        if (_musicLeaves)
            StopMusic();
        _musicLeaves = false;
    }

    private void StopMusic()
    {
        Music = null;
        MusicStarted = false;
    }

    private void Draw(CinematicShot shot)
    {
        Time++;
        Drew = true;
        // Even steps, neither all of one nor of the other, as the ticks on either side of a dissolve are that.
        _dissolved++;
        var over = _dissolves[ShotIndex];
        var seen = _dissolved > over ? 0 : 1 - _dissolved / (over + 1f);
        if (Leaving is { } leaving)
            Leaving = leaving with { Time = leaving.Time + 1, Seen = seen };
        GameSeen = ShotIndex == 0 ? seen : 0;
        StepCaptions();
        StepFades();
    }

    // ---- Captions (cinematictext.cpp) -------------------------------------------------------------------------------

    /// <summary>A shot's captions, with the next one's place and how many pictures have been drawn since the shot began.</summary>
    private sealed class CaptionList(IReadOnlyList<CinematicCaption> captions, int shot)
    {
        private int _next, _clock;

        /// <summary>A picture's been drawn: the caption that's come due with it, or null. One a tick (<c>Cinematic.ShowDueCaption</c>, <c>0x800549ac</c>; <c>ReadCaption</c>, <c>0x80054a90</c>).</summary>
        public (CinematicCaption Caption, (int, int) Place)? Step()
        {
            _clock++;
            return _next < captions.Count && captions[_next].Start <= _clock ? (captions[_next], (shot, _next++)) : null;
        }
    }

    private void StepCaptions()
    {
        // One whose time has come replaces the one showing, and the newer shot's comes last.
        foreach (var list in new[] { _captionsLeaving, _captions })
        {
            if (list?.Step() is not var (caption, place) || caption.End - caption.Start is not (> 0 and var length))
                continue;
            _caption = ScriptRunner.Named(caption.Text, _leader);
            _captionLeft = length;
            _captionPlace = place;
        }
        // Cinematic.DrawCaption: drawn while it has a tick left, then counted down.
        Caption = _captionLeft >= 1 ? _caption : null;
        _captionLeft = Math.Max(0, _captionLeft - 1);
    }

    // ---- Fades (Cinematic.StepFades, 0x800541f0) ---------------------------------------------------------------------

    /// <summary>
    /// How many ticks a fade takes to come to its colour, and how many it's drawn after that. The ramp is the length less 4 ticks, and the overlay stays 64 more after its hold; a fade of under 5
    /// in the table, under 10 ticks (the Shadow's lightning), ramps for its length and stops at once.
    /// </summary>
    public static (int Ramp, int Stays) FadeTicks(CinematicFade fade) => fade.Length < 10 ? (fade.Length, fade.Hold) : (fade.Length - 4, fade.Hold + 0x40);

    /// <summary>A shot's fades, with the next one's place and the shot's clock.</summary>
    private sealed class FadeList(IReadOnlyList<CinematicFade> fades, int shot)
    {
        private int _next;

        public int Clock { get; private set; }

        /// <summary>A tick of it: the fade that starts on it, or null.</summary>
        public (CinematicFade Fade, (int, int) Place)? Step()
        {
            var before = Clock++;
            return _next < fades.Count && before <= fades[_next].Start && fades[_next].Start <= Clock ? (fades[_next], (shot, _next++)) : null;
        }
    }

    private void StepFades()
    {
        var ticks = 1;
        // The newer shot's comes last.
        foreach (var list in new[] { _fadesLeaving, _fades })
        {
            if (list?.Step() is not var (fade, place))
                continue;
            var (ramp, stays) = FadeTicks(fade);
            // The tick it starts on takes the ticks since it was due as well as the tick's own.
            ticks = (1 + list.Clock - fade.Start) & 0xFFFF;
            _fadeLeft = stays + ramp;
            _fadeRate = (float)(1.0 / ramp);
            switch (fade.Color)
            {
                case CinematicFadeColor.Clear:
                    // From the colour showing back to the picture.
                    _fadeRate = -_fadeRate;
                    _fadeProgress = 1;
                    break;
                case CinematicFadeColor.Black:
                    (_r, _g, _b, _fadeProgress) = (0, 0, 0, 0);
                    break;
                case CinematicFadeColor.White:
                    (_r, _g, _b, _fadeProgress) = (255, 255, 255, 0);
                    break;
                case CinematicFadeColor.Red:
                    (_r, _g, _b, _fadeProgress) = (255, 0, 0, 0);
                    break;
            }
            _fadePlace = place;
        }
        if (_fadeLeft == 0)
        {
            Fade = new Rgba(_r, _g, _b, 0);
            FadePlace = null;
            return;
        }
        FadePlace = _fadePlace;
        _fadeLeft = Math.Max(0, _fadeLeft - ticks);
        _fadeProgress = Math.Clamp(_fadeProgress + _fadeRate * ticks, 0, 1);
        Fade = new Rgba(_r, _g, _b, ColorBytes.Single(_fadeProgress * 255f));
    }
}
