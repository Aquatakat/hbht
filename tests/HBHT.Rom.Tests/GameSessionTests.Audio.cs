using HBHT.Core;
using HBHT.Core.Events;
using HBHT.Core.Scripts;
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
