using HBHT.Core;
using HBHT.Core.Audio;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;
using Godot;

namespace HBHT.Game;

/// <summary>
/// A cinematic over everything (game mode 0xE): its picture (<see cref="CinematicScreen"/>), the music the player says (<see cref="CinematicPlayer.Music"/>), and what else is heard in it (<see cref="CinematicSounds"/>). The session steps it a tick at a time and carries out
/// its end (<see cref="Core.GameSession.Cinematic"/>); this draws what each tick left (<see cref="Draw"/>).
/// </summary>
public partial class CinematicLayer : CanvasLayer
{
    private readonly CinematicScreen _picture;
    private readonly GameAudio? _audio;
    private readonly CinematicSoundMixer? _mixer;
    private SoundHandle _music;
    // What's heard beside the music, by the tick, or null for one of the game's own, which have nothing.
    private CinematicSounds? _sounds;
    private CinematicTimeline? _clock;
    private int _tick;
    private CinematicRecord? _playing;
    private SaveGame? _game;

    public CinematicLayer(PluginSet plugins, Models models, GameAudio? audio)
    {
        Name = "Cinematic";
        Layer = PauseMenuView.MenuLayer + 1;
        Visible = false;
        _audio = audio;
        _mixer = audio is null ? null : new CinematicSoundMixer(audio);
        _picture = new CinematicScreen(() => plugins, models, () => _game ?? throw new InvalidOperationException("No cinematic is playing."));
        _picture.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_picture);
    }

    /// <summary>The UI screen the captions are on, whose lines and filter the game sets.</summary>
    public UiScreen Screen => _picture.Screen;

    /// <summary>The 3D view, whose antialiasing the game sets.</summary>
    public SubViewport Viewport => _picture.Viewport;

    /// <summary>Whether a cinematic has shots made of the game's places, under skies of their own.</summary>
    public static bool HasComposed(CinematicRecord cinematic) => cinematic.Shots.Any(s => s.Shot is not null);

    /// <summary>Shows a cinematic the session has started, framed to its aspect ratio, with nothing drawn yet.</summary>
    /// <param name="game">The game it's played in, which its composed shots are shown in copies of.</param>
    /// <param name="placement">How the game's sky places what's in it.</param>
    /// <param name="density">How many times the original's drops the player has rain and snow have.</param>
    public void Play(CinematicRecord cinematic, GameState game, Core.Sky.SkyPlacement placement, float density)
    {
        (_playing, _game) = (cinematic, HasComposed(cinematic) ? game.Save() : null);
        (_sounds, _clock, _tick) = (null, null, -1);
        if (_audio is not null && CinematicSounds.HasAny(cinematic))
        {
            _clock = new CinematicTimeline(cinematic, "");
            _sounds = new CinematicSounds(game.Plugins, _clock, CinematicSounds.LengthsOf(_audio.Bank));
        }
        (_picture.Shots.Placement, _picture.Shots.RainDensity) = (placement, density);
        _picture.MakeReady(cinematic, -1);
        _picture.Aspect = cinematic.Aspect;
        _picture.SetOver(null, default);
        // What's on the screen now is the game as it was till this tick, which a cinematic may dissolve in from.
        _picture.Held = cinematic.Shots is [{ Dissolve: > 0 }, ..] && GetViewport().GetTexture().GetImage() is { } was ? ImageTexture.CreateFromImage(was) : null;
        Visible = true;
    }

    /// <summary>Steps the player on silently to a shot's tick, for the command line's screenshots, and shows it.</summary>
    public void SkipTo(CinematicPlayer player, int shot, int time)
    {
        while (!player.Ended && !(player.ShotIndex == shot && player.Shot is not null && player.Time >= time))
            player.Step();
        if (player.Shot is not { } current)
            return;
        _picture.Show(current, LeavingOf(player));
        StopMusic();
        if (CinematicMusic.At(player.Cinematic, player.ShotIndex, player.Time) is { Sequence: { } music, Ticks: var ticks })
            StartMusic(music, ticks);
        _picture.Pose(player.Time, player.Caption, player.Fade, player.Leaving, player.GameSeen);
        Hear(player);
    }

    private static CinematicShot? LeavingOf(CinematicPlayer player) => player.Leaving is { } leaving ? player.Cinematic.Shots[leaving.Shot] : null;

    /// <summary>
    /// Draws the tick the session stepped: a shot that started shows, over the one it's dissolving in from if it is, a shot freed leaves its picture holding until the
    /// next, music starts, plays on or stops as the player says, and a tick that drew poses the shot at its time with its caption and fade.
    /// </summary>
    public void Draw(CinematicPlayer player)
    {
        if (player.ShotStarted && player.Shot is { } shot)
            _picture.Show(shot, LeavingOf(player));
        if (player is { MusicStarted: true, Music: { } music })
            StartMusic(music);
        else if (player.Music is null)
            StopMusic();
        if (player.Drew)
            _picture.Pose(player.Time, player.Caption, player.Fade, player.Leaving, player.GameSeen);
        Hear(player);
        if (_playing is { } cinematic && player.Shot is not null)
            _picture.MakeReady(cinematic, player.ShotIndex);
    }

    /// <summary>What's heard on the tick that's shown, beside the music: nothing once it's been skipped.</summary>
    private void Hear(CinematicPlayer player)
    {
        if (_sounds is not { } sounds || _clock is not { } clock)
            return;
        if (player.Skipped || player.ShotIndex < 0)
        {
            _mixer!.Stop();
            return;
        }
        // A tick that draws nothing is the one after the last that did.
        _tick = player.Drew || player.Shot is not null ? clock.Shots[player.ShotIndex].First + player.Time - 2 : _tick + 1;
        _mixer!.Hear(_tick, sounds.At(_tick, shot => player.Cinematic.Shots[shot].Shot is { } its ? _picture.PlayOf(its) : null));
    }

    /// <summary>The cinematic has ended: its music stops, its picture goes and the layer hides.</summary>
    public void End()
    {
        StopMusic();
        _mixer?.Stop();
        _picture.Show(null);
        (_playing, _game, _sounds, _clock) = (null, null, null, null);
        Visible = false;
    }

    /// <summary>
    /// Starts a shot's music, <paramref name="ticks"/> in, looped and centred (the pan 0x80, <c>0x80053ed4</c>) at the louder of the two volumes as they are now (<c>Cinematic.StartShot</c>).
    /// </summary>
    private void StartMusic(RecordId sequence, int ticks = 0)
    {
        StopMusic();
        if (_audio is null)
            return;
        var volume = Math.Max(GameAudio.Volume(_audio.SoundVolume), GameAudio.Volume(_audio.MusicVolume));
        _music = _audio.StartMidway(sequence, volume, 0x80, ticks);
    }

    private void StopMusic()
    {
        if (_audio is not null && !_music.Equals(default(SoundHandle)))
            _audio.Stop(_music);
        _music = default;
    }
}
