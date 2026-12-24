using HBHT.Core;
using HBHT.Core.Cinematics;
using HBHT.Core.Events;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>What the session plays itself, so a headless session's audio is the runtime's: the credits' and cinematics' music, and a script's sounds.</summary>
public sealed partial class GameSessionTests
{
    [Fact]
    public void TheCreditsPlayTheirMusicOverTheGamesMutedUntilTheyEnd()
    {
        var (session, host) = Start();
        var audio = session.Zone.Audio;
        Tick(session);
        session.OpenMenu();
        session.MenuClosed(PauseExit.Credits);
        Assert.IsType<Transition.PlayCredits>(host.Transitions[^1]);
        Assert.True(audio.Muted);
        session.Credits!.Roll.Skip();
        Tick(session);
        Assert.Equal(new Transition.EndCredits(Ending: false), host.Transitions[^1]);
        Assert.False(audio.Muted);
    }

    [Fact]
    public void ACinematicStopsTheMusicAndEverySound()
    {
        var (session, _) = Start();
        var audio = session.Zone.Audio;
        Tick(session);
        audio.Music = session.Game.Sounds.TitleMusic;
        audio.Play(session.Game.Sounds.GoldGained, 300);
        Assert.Equal(1, audio.SoundsPlaying);
        session.PlayCinematic(Data.Set.Get<CinematicRecord>(RecordId.Decimal(RecordTypes.Cinematic, 2)), fromTheatre: false);
        Assert.Null(audio.Music);
        Assert.Equal(0, audio.SoundsPlaying);
    }

    /// <summary>The game's four have each shot start its own music, stopped at the cut, and the music at any moment is worked out from the record alike.</summary>
    [Fact]
    public void EveryShotOfTheGamesCinematicsStartsItsMusicAndStopsItAtTheCut()
    {
        foreach (var cinematic in Data.Set.All<CinematicRecord>(RecordTypes.Cinematic))
        {
            var player = new CinematicPlayer(cinematic, "Alaron");
            var (ticks, started) = (0, 0);
            for (player.Step(); player.Shot is not null || player.ShotIndex < cinematic.Shots.Count - 1; player.Step())
            {
                Assert.Equal(player.ShotStarted, player.MusicStarted);
                Assert.Equal(player.Shot?.Music, player.Music);
                started += player.MusicStarted ? 1 : 0;
                ticks = player.MusicStarted || player.Music is null ? 0 : ticks + 1;
                Assert.Equal(new CinematicMusic(player.Music, ticks), CinematicMusic.At(cinematic, player.ShotIndex, player.Shot is null ? player.Time + 1 : player.Time));
            }
            Assert.Equal(cinematic.Shots.Count, started);
            Assert.Null(player.Music);
        }
    }

    [Fact]
    public void AScriptsSoundsPlayAsOneShots()
    {
        var (session, _) = Start();
        var subject = Script(0xFFF0);
        session.Game.UseTriggers(new Triggers([new TriggerRecord(RecordId.Decimal(RecordTypes.Trigger, 9000), GameEvents.ScriptEnded, subject, null,
            [new ScriptOp.PartyAddGold(10), new ScriptOp.PartyAddExperience(Ids.Alaron, 50)])]));
        var audio = session.Zone.Audio;
        Assert.Equal(0, audio.SoundsPlaying);
        session.FireInPlace(GameEvents.ScriptEnded, subject, _ => { });
        Assert.Equal(2, audio.SoundsPlaying);
    }
}
