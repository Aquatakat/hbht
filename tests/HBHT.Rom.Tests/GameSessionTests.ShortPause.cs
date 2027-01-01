using System.Globalization;
using HBHT.Core;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using HBHT.Core.Headless;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The short pause, the port's (the user's, Dec 6, 2026), headless, on NA 1.0's data: Start in a battle off the player's drawn turn, in a
/// cinematic and in a cut-scene brings up the title's menu with what can be done there, holding what's under it, which the rules never see.
/// </summary>
public sealed partial class GameSessionTests
{
    /// <summary>The battle's settings each run plays by: stepped live, drawn from the recording under the original turns, and Start Early.</summary>
    public static TheoryData<string> BattleSettings => ["live", "drawn", "early"];

    private static SessionSettings Playing(string how) => how switch
    {
        "drawn" => SessionSettings.Original with { Camera = CameraStyle.Enhanced },
        "early" => SessionSettings.Original with { CombatTurns = CombatTurns.StartEarly },
        _ => SessionSettings.Original,
    };

    [Theory]
    [MemberData(nameof(BattleSettings))]
    public void StartOffThePlayersTurnHoldsTheBattleAndTheRulesNeverSeeIt(string how)
    {
        var settings = Playing(how);
        var plain = Fight(settings, pauseAt: []);
        // Paused in the intro's fade, and twice more off the player's turn, each held a while and closed.
        var paused = Fight(settings, pauseAt: [20, 400, 900]);
        Assert.True(paused.Pauses >= 2, $"paused {paused.Pauses} times");
        Assert.Equal(plain.Rules.Count, paused.Rules.Count);
        for (var i = 0; i < plain.Rules.Count; i++)
        {
            if (plain.Rules[i] != paused.Rules[i])
                Assert.Fail($"The rules part at tick {i}:\nno press: {plain.Rules[i]}\npaused:   {paused.Rules[i]}");
        }
        Assert.Equal(plain.Log, paused.Log);
    }

    /// <summary>A fight against two rats, the player skipping each turn, Start pressed at the first tick off the player's turn from each of <paramref name="pauseAt"/>.</summary>
    private (List<string> Rules, IReadOnlyList<string> Log, int Pauses) Fight(SessionSettings settings, int[] pauseAt)
    {
        var (session, host) = Start();
        var trek = session.Trek;
        var rat = RecordId.Hex(RecordTypes.Entity, 0x026E);
        var (id, _, rats) = Data.Of<EncounterObject>().First(p => p.Object is { MinSize: 2, MaxSize: 2 }
            && p.Object.Enemies.All(e => e.Entity == rat));
        var (place, terrain) = trek.Here();
        session.CueBattle(BattleSetup.WithParty(BattleSource.Encounter, id, rats, place, terrain, ambush: false) with { Arena = Battlefield.Chunk(1) });
        var step = SessionStep.Trek;
        for (var i = 0; i < 200 && step != SessionStep.BattleCued; i++)
            step = Tick(session, settings);
        Assert.Equal(SessionStep.BattleCued, step);
        session.BeginBattle();
        var drawing = session.Drawing!;
        var battle = session.Battle!;
        // Run ahead with no clock, so both runs run as far.
        drawing.Budget = null;
        var rules = new List<string>();
        drawing.Recorded = f => rules.Add(string.Create(CultureInfo.InvariantCulture,
            $"{f.Tick} {f.State} {f.Current?.Slot} {string.Join(" ", f.Bodies.Select(b => $"{b.Combatant.Slot}:{b.Centre.X:R},{b.Centre.Y:R},{b.Centre.Z:R}"))}"));
        var pauses = 0;
        var next = 0;
        for (var t = 0; t < 1500 && session.Battle is not null; t++)
        {
            if (next < pauseAt.Length && t >= pauseAt[next] && drawing.PausesShort && !battle.Over)
            {
                next++;
                pauses++;
                var frame = drawing.Frame;
                var recorded = rules.Count;
                Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Start));
                Assert.Equal((GameMode.ShortPause, ShortPauseOver.Battle), (session.Mode, session.ShortPause!.Over));
                Assert.Equal([SystemItem.Options, SystemItem.Quit], session.ShortPause.Menu.Items.Rows);
                Assert.Null(host.Transitions.OfType<Transition.PauseBattle>().FirstOrDefault());
                for (var i = 0; i < 45; i++)
                    Assert.Equal(SessionStep.ShortPaused, Tick(session, settings));
                // Nothing was stepped or drawn onward: the frame drawn is the one it came up on.
                Assert.Same(frame, drawing.Frame);
                Assert.Equal(recorded, rules.Count);
                Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Start));
                // The world brightens back over 13 ticks, the battle held through them, and goes on from the tick it came up on.
                Assert.Equal(WorldTint.Ticks, Leave(session, settings));
                Assert.Same(frame, drawing.Frame);
                Assert.Equal(recorded, rules.Count);
                Assert.Equal(GameMode.Combat, session.Mode);
            }
            // The player skips each turn as it's drawn.
            if (drawing.TakesPresses && battle.State == CombatState.Turn && !battle.Fade.Fading)
                session.Press(MenuAction.TabPrevious);
            Tick(session, settings);
        }
        return (rules, battle.Log, pauses);
    }

    /// <summary>Ticks the short pause out as it leaves, each tick held, and says how many it took.</summary>
    private static int Leave(GameSession session, SessionSettings? settings = null)
    {
        var ticks = 0;
        while (session.ShortPause is not null && ticks < 60)
        {
            Assert.Equal(SessionStep.ShortPaused, Tick(session, settings));
            ticks++;
        }
        Assert.Null(session.ShortPause);
        return ticks;
    }

    [Fact]
    public void AConversationsShortPauseHoldsTrekAndItGoesOnAsIfUnpaused()
    {
        // The same conversation twice, one paused 40 ticks and closed: from its close on, trek's tick for tick the same.
        var plain = Converse(pause: false);
        var paused = Converse(pause: true);
        Assert.Equal(plain, paused);
    }

    private List<string> Converse(bool pause)
    {
        var (session, _) = Start("G14", 40, 40);
        Tick(session);
        var talk = Data.Set.Get<ScriptRecord>(RecordId.Parse("aidyn:script/0x037A"));
        session.Trek.ShowBackdrop(talk);
        for (var i = 0; i < 30; i++)
            Tick(session);
        Assert.Equal(GameMode.Conversation, session.Mode);
        if (pause)
        {
            var before = Snapshot(session);
            Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Start));
            Assert.Equal((GameMode.ShortPause, ShortPauseOver.Conversation), (session.Mode, session.ShortPause!.Over));
            Assert.Equal([SystemItem.Options, SystemItem.Quit], session.ShortPause.Menu.Items.Rows);
            for (var i = 0; i < 40; i++)
                Assert.Equal(SessionStep.ShortPaused, Tick(session));
            Assert.Equal(before, Snapshot(session));
            session.Press(MenuAction.Back);
            Assert.Equal(WorldTint.Ticks, Leave(session));
            Assert.Equal(before, Snapshot(session));
            Assert.Equal(GameMode.Conversation, session.Mode);
        }
        var after = new List<string>();
        for (var i = 0; i < 200; i++)
        {
            if (i % 50 == 25)
                session.Press(MenuAction.Accept);
            Tick(session);
            after.Add(Snapshot(session));
        }
        return after;
    }

    /// <summary>Trek as it stands: the clock, the player, the wanderers and the conversation's page.</summary>
    private static string Snapshot(GameSession session)
    {
        var trek = session.Trek;
        return string.Create(CultureInfo.InvariantCulture,
            $"{session.Game.Clock.Time} {trek.Player.Sphere.Position} {trek.Conversation?.Runner.Status} {trek.Conversation?.Runner.Page?.Line} {string.Join(";", trek.Wanderers.All.Select(w => w.Body.Sphere.Position))}");
    }

    [Fact]
    public void StartStillDoesNothingInAPopupOrABackdropsPage()
    {
        var (session, _) = Start("G14", 40, 40);
        Tick(session);
        session.Trek.Use.Tell("Hello.");
        for (var i = 0; i < 30; i++)
            Tick(session);
        Assert.Equal(GameMode.Popup, session.Mode);
        Assert.Equal(PressOutcome.Ignored, session.Press(MenuAction.Start));
        Assert.Null(session.ShortPause);
    }

    [Fact]
    public void StartOnThePlayersTurnStillOpensThePauseMenu()
    {
        var (session, host) = Start();
        var trek = session.Trek;
        var rat = RecordId.Hex(RecordTypes.Entity, 0x026E);
        var (id, _, rats) = Data.Of<EncounterObject>().First(p => p.Object is { MinSize: 2, MaxSize: 2 }
            && p.Object.Enemies.All(e => e.Entity == rat));
        var (place, terrain) = trek.Here();
        session.CueBattle(BattleSetup.WithParty(BattleSource.Encounter, id, rats, place, terrain, ambush: false) with { Arena = Battlefield.Chunk(1) });
        for (var i = 0; i < 200 && Tick(session) != SessionStep.BattleCued; i++)
        {
        }
        session.BeginBattle();
        var battle = session.Battle!;
        for (var i = 0; i < 3000 && !(battle.State == CombatState.Turn && battle.Current?.Slot == 0 && !battle.Fade.Fading); i++)
            Tick(session);
        Assert.False(session.Drawing!.PausesShort);
        host.Transitions.Clear();
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Start));
        Assert.Null(session.ShortPause);
        for (var i = 0; i < 5; i++)
            Tick(session);
        Assert.Equal(new Transition.PauseBattle(PartyTab: true, CanFlee: true), Assert.Single(host.Transitions));
        Assert.Equal(GameMode.Menu, session.Mode);
    }

    [Fact]
    public void ACinematicsShortPauseHoldsItAndItsSkipSkipsIt()
    {
        var (session, host) = Start("G14", 40, 40);
        var cinematic = Data.Set.Get<CinematicRecord>(RecordId.Decimal(RecordTypes.Cinematic, 0));
        session.PlayCinematic(cinematic, fromTheatre: true);
        var player = session.Cinematic!.Player;
        for (var i = 0; i < 10; i++)
            Tick(session);
        var (shot, time) = (player.Shot, player.Time);

        // Start brings it up, its cursor on Skip, and holds the cinematic where it was.
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Start));
        var pause = session.ShortPause!;
        Assert.Equal((GameMode.ShortPause, ShortPauseOver.Cinematic), (session.Mode, pause.Over));
        Assert.Equal([SystemItem.Skip, SystemItem.Options, SystemItem.Quit], pause.Menu.Items.Rows);
        Assert.Equal(SystemItem.Skip, pause.Menu.Items.Current);
        for (var i = 0; i < 40; i++)
            Assert.Equal(SessionStep.ShortPaused, Tick(session));
        Assert.Equal((shot, time), (player.Shot, player.Time));
        Assert.True(session.Zone.Audio.Holding);
        Assert.False(player.Skipped);
        Assert.Equal(WorldTint.Dark, pause.Tint);

        // B closes it: it takes no press as the world brightens back, the cinematic still held, and then goes on from where it was held.
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Back));
        Assert.True(pause.Leaving);
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Start));
        Assert.Equal(WorldTint.Ticks, Leave(session));
        Assert.Equal((shot, time), (player.Shot, player.Time));
        Assert.False(session.Zone.Audio.Holding);
        Assert.Equal(SessionStep.Cinematic, Tick(session));
        Assert.Equal(time + 1, player.Time);

        // Start, then A on Skip, skips it, as B does at once.
        session.Press(MenuAction.Start);
        for (var i = 0; i < 20; i++)
            Tick(session);
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Accept));
        Leave(session);
        Assert.True(player.Skipped);
        for (var i = 0; i < 10 && session.Mode == GameMode.Cinematic; i++)
            Tick(session);
        Assert.Equal(GameMode.Trek, session.Mode);
        Assert.Empty(host.Transitions.OfType<Transition.Quit>());
    }

    /// <summary>The ending's credits take a cinematic's presses, which 1.0's don't: Start holds them, their music with them, the menu heard over them, and its Skip or B ends the game. A does nothing.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheEndingsCreditsCanBePausedAndSkipped(bool fromPause)
    {
        var host = HeadlessHost.NewGame(Data.Set, HeadlessOptions.Default with { SkipCredits = false });
        Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
        var session = host.Session;
        session.Cue(Data.Set.Get<ScriptRecord>(RecordId.Parse("aidyn:script/0x04FE")), new ScriptStart(128), RecordId.Parse("aidyn:chunk/4/A01"));
        Assert.Equal(HostRun.Done, host.RunUntil(h => h.Session.Credits?.Roll.Lines.Any() == true, 100_000));
        var roll = session.Credits!.Roll;
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Accept));
        Assert.Equal((GameMode.Credits, false), (session.Mode, roll.Ended));
        if (fromPause)
        {
            session.Press(MenuAction.Start);
            Assert.Equal((GameMode.ShortPause, ShortPauseOver.Credits), (session.Mode, session.ShortPause!.Over));
            var was = roll.Lines.ToList();
            for (var i = 0; i < 40; i++)
                Assert.Equal(SessionStep.ShortPaused, Tick(session));
            Assert.Equal(was, roll.Lines);
            Assert.True(session.Zone.Audio is { Holding: true, Muted: true, SoundVolume: > 0, MusicVolume: 0 });
            session.Press(MenuAction.Accept);
            Leave(session);
        }
        else
        {
            session.Press(MenuAction.Back);
        }
        Assert.Equal(HostRun.Ended, host.RunUntil(_ => false, 100));
        Assert.Equal(HostEnd.GameOver, host.End);
        Assert.False(session.Zone.Audio.Muted);
    }

    [Fact]
    public void ACutScenesShortPauseHoldsItAndOptionsGoAndComeBack()
    {
        var (session, host) = Start("G14", 40, 40);
        Tick(session);
        var ambush = Data.Set.Get<ScriptRecord>(RecordId.Parse("aidyn:script/0x0365"));
        var (_, map, dialogue) = Data.Of<ScriptObject>().First(d => d.Object.Plays == ambush.Id && d.Object.Stage is not null);
        session.Cue(ambush, new ScriptStart(dialogue.Marks, map.ObjectId(dialogue.Index)), dialogue.Stage!.Value);
        var step = SessionStep.Trek;
        for (var i = 0; i < 200 && step != SessionStep.CutSceneCued; i++)
            step = Tick(session);
        session.BeginCutScene();
        var scene = session.Scene!;
        for (var i = 0; i < 1200 && !(scene.Accepts && scene.Page is not null); i++)
            Tick(session);
        Assert.Equal(GameMode.CutScene, session.Mode);
        var camera = (scene.Camera.Position, scene.Camera.Aim);
        var status = (scene.Runner.Status, scene.Runner.Page?.Line);

        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Start));
        var pause = session.ShortPause!;
        Assert.Equal((GameMode.ShortPause, ShortPauseOver.CutScene), (session.Mode, pause.Over));
        Assert.Equal([SystemItem.Options, SystemItem.Quit], pause.Menu.Items.Rows);
        for (var i = 0; i < 30; i++)
            Assert.Equal(SessionStep.ShortPaused, Tick(session));
        Assert.Equal(camera, (scene.Camera.Position, scene.Camera.Aim));

        // Options opens the options as the pause menu's do, and B comes back to the list.
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Accept));
        Assert.Equal(SystemPage.Options, pause.Menu.Page);
        for (var i = 0; i < 20; i++)
            Tick(session);
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Back));
        for (var i = 0; i < 20; i++)
            Tick(session);
        Assert.Equal(SystemPage.List, pause.Menu.Page);

        // Quit Game asks the pause menu's question; B takes it down, and Start closes the short pause.
        session.Press(MenuAction.Down);
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Accept));
        Assert.Equal([SystemMenu.QuitToDesktop, SystemMenu.ReturnToTitle], pause.Menu.Quitting!.Choices.Rows.Take(2));
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Back));
        Assert.Null(pause.Menu.Quitting);
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Start));
        Leave(session);
        Assert.Equal(camera, (scene.Camera.Position, scene.Camera.Aim));
        Assert.Equal(SessionStep.CutScene, Tick(session));
        Assert.Equal(status, (scene.Runner.Status, scene.Runner.Page?.Line));

        // Return to Title is the pause menu's.
        session.Press(MenuAction.Start);
        for (var i = 0; i < 20; i++)
            Tick(session);
        session.Press(MenuAction.Down);
        session.Press(MenuAction.Accept);
        session.Press(MenuAction.Down);
        session.Press(MenuAction.Accept);
        Assert.IsType<Transition.ToTitle>(host.Transitions.Last());
    }
}
