using HBHT.Core;
using HBHT.Core.Items;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The controls, headless, on NA 1.0's data: each press goes to the mode that runs (<see cref="GameSession.Press"/>), as the
/// runtime sends them, and what it comes to is returned.
/// </summary>
public sealed partial class GameSessionTests
{
    [Fact]
    public void InTrekStartOpensTheMenuAUsesWhatIsReachedAndBRaisesThePortraits()
    {
        // Away from I08, where a new game's first steps cue the opening's cut-scene.
        var (session, _) = Start("G14", 40, 40);
        var hud = session.Trek.Hud;
        Tick(session);
        var shown = hud.Portraits.Shown;
        // Nothing is within reach where the player stands.
        Assert.Equal(PressOutcome.Ignored, session.Press(MenuAction.Accept));
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Back));
        Assert.Equal(!shown, hud.Portraits.Shown);
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Back));
        Assert.Equal(shown, hud.Portraits.Shown);
        Assert.Equal(PressOutcome.Ignored, session.Press(MenuAction.Details));
        Assert.Equal(PressOutcome.Ignored, session.Press(MenuAction.None));
        Assert.Equal(PressOutcome.MenuOpened, session.Press(MenuAction.Start));
        Assert.Equal(GameMode.Menu, session.Mode);
        session.Menu.CloseNow();
        Assert.Equal(SessionStep.MenuClosed, Tick(session));

        // With the free camera flying, the world is frozen: A and B do nothing, and Start still opens the menu.
        session.Tick(SessionSettings.Original, () => new Core.Controls.PlayerInput(System.Numerics.Vector2.Zero), frozen: true, _ => null);
        Assert.Equal(PressOutcome.Ignored, session.Press(MenuAction.Back));
        Assert.Equal(PressOutcome.Ignored, session.Press(MenuAction.Accept));
        Assert.Equal(PressOutcome.MenuOpened, session.Press(MenuAction.Start));
        session.Menu.CloseNow();
        Tick(session);

        // Trek's input is dead while it fades into a cut-scene.
        var ambush = Data.Set.Get<ScriptRecord>(RecordId.Parse("aidyn:script/0x0365"));
        var (_, map, dialogue) = Data.Of<ScriptObject>().First(d => d.Object.Plays == ambush.Id && d.Object.Stage is not null);
        session.Cue(ambush, new ScriptStart(dialogue.Marks, map.ObjectId(dialogue.Index)), dialogue.Stage!.Value);
        Tick(session);
        Assert.Equal(PressOutcome.Ignored, session.Press(MenuAction.Start));
        Assert.Equal(PressOutcome.Ignored, session.Press(MenuAction.Accept));
        Assert.Equal(PressOutcome.Ignored, session.Press(MenuAction.Back));
    }

    [Fact]
    public void APopupTakesAAndBAndTheStickAndNothingElse()
    {
        var (session, _) = Start();
        session.Trek.Use.Tell("Something.");
        Assert.Equal(GameMode.Popup, session.Mode);
        // It takes nothing while it fades in, and nothing reaches trek under it.
        Assert.Equal(PressOutcome.Ignored, session.Press(MenuAction.Accept));
        Settle(session);
        Assert.Equal(PressOutcome.Ignored, session.Press(MenuAction.Start));
        Assert.Equal(PressOutcome.Ignored, session.Press(MenuAction.Details));
        Assert.Equal(GameMode.Popup, session.Mode);
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Accept));
        Assert.Null(session.Trek.Use.Popup);
        Assert.Equal(GameMode.Trek, session.Mode);

        // It fades out over trek, which takes presses again at once.
        Assert.NotNull(session.Trek.Use.Leaving);
        Assert.Equal(PressOutcome.MenuOpened, session.Press(MenuAction.Start));
        session.Menu.CloseNow();

        session.Trek.Use.Tell("Again.");
        Settle(session);
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Back));
        Assert.Equal(GameMode.Trek, session.Mode);
    }

    /// <summary>Ticks until trek's popup has faded in.</summary>
    private static void Settle(GameSession session)
    {
        for (var i = 0; i < 10 && session.Trek.Use.Popup is { IsOpen: false }; i++)
            Tick(session);
        Assert.True(session.Trek.Use.Popup!.IsOpen);
    }

    [Fact]
    public void ThePortraitsComeUpAndTheMinimapGrowsAsTrekIsBuiltAgainAfterABackdropOrACutSceneButNotASign()
    {
        var (session, _) = Start("G14", 40, 40);
        var trek = session.Trek;
        var hud = trek.Hud;
        Tick(session);
        Assert.True(hud.Portraits.Shown && hud.Minimap.Large);

        // The stick lowers them; standing still after doesn't raise them.
        void Lower()
        {
            session.Tick(SessionSettings.Original, () => new Core.Controls.PlayerInput(new System.Numerics.Vector2(0, 0.3f)), false, _ => null);
            for (var i = 0; i < 10; i++)
                Tick(session);
            Assert.False(hud.Portraits.Shown || hud.Minimap.Large);
        }
        Lower();

        // A sign shows in the box over trek, which stays: they stay down.
        var sign = Data.Set.All<ScriptRecord>(RecordTypes.Script).First(d => d.Mode == ScriptMode.Sign
            && Data.Of<ScriptObject>().Any(o => o.Object.Plays == d.Id));
        trek.ShowBackdrop(sign);
        for (var i = 0; i < 20 && trek.Conversation is not null; i++)
            session.Press(MenuAction.Accept);
        Assert.Null(trek.Conversation);
        Assert.False(hud.Portraits.Shown || hud.Minimap.Large);

        // A backdrop, here the help menu, leaves trek and comes back through InitGameTrek: they come up.
        session.MenuClosed(PauseExit.Help);
        for (var i = 0; i < 10 && trek.Conversation is not null; i++)
            session.Press(MenuAction.Back);
        Assert.Null(trek.Conversation);
        Assert.True(hud.Portraits.Shown && hud.Minimap.Large);
        for (var i = 0; i < 120 && session.Mode != GameMode.Trek; i++)
            Tick(session);
        Lower();

        // So does a cut-scene's end.
        var ambush = Data.Set.Get<ScriptRecord>(RecordId.Parse("aidyn:script/0x0365"));
        var (_, map, dialogue) = Data.Of<ScriptObject>().First(d => d.Object.Plays == ambush.Id && d.Object.Stage is not null);
        session.Cue(ambush, new ScriptStart(dialogue.Marks, map.ObjectId(dialogue.Index)), dialogue.Stage!.Value);
        for (var i = 0; i < 200 && Tick(session) != SessionStep.CutSceneCued; i++)
        {
        }
        session.BeginCutScene();
        Tick(session);
        session.EndCutScene();
        Assert.True(hud.Portraits.Shown && hud.Minimap.Large);
    }

    [Fact]
    public void TheHelpMenusPageTakesAAndBAndFadesOutOnceItsScriptEnds()
    {
        var (session, host) = Start("G14", 40, 40);
        session.MenuClosed(PauseExit.Help);
        var trek = session.Trek;
        Assert.Equal(GameMode.Backdrop, session.Mode);
        Assert.True(session.Held);
        var page = trek.Backdrop!;
        // The page fades in over the first ticks, the world held under it.
        Assert.Equal(0, page.Alpha);
        for (var i = 0; i < 60 && page.Alpha < 255; i++)
            Assert.Equal(SessionStep.Held, Tick(session));
        Assert.Equal(255, page.Alpha);
        Assert.Equal(Ids.Script(0x054B), trek.Conversation!.Runner.Script.Id);
        var top = page.Layout!;
        Assert.True(top.Choices.Count > 1, "the help menu's first page lists its topics");

        // The stick moves the cursor; a backdrop's page wraps.
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Down));
        Assert.Equal(1, page.Highlight);
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Up));
        Assert.Equal(0, page.Highlight);
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Up));
        Assert.Equal(top.Choices.Count - 1, page.Highlight);
        Assert.Equal(PressOutcome.Ignored, session.Press(MenuAction.Start));

        // A takes the cursor's choice: the first topic opens, on a new page.
        session.Press(MenuAction.Down);
        var changes = host.ConversationChanges;
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Accept));
        Assert.True(host.ConversationChanges > changes);
        Assert.NotSame(top, page.Layout);
        Assert.Equal(0, page.Highlight);

        // B takes the last choice, back and then Exit Help, until the script ends; the page fades out, and the game goes on.
        for (var i = 0; i < 5 && trek.Conversation is not null; i++)
            Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Back));
        Assert.Null(trek.Conversation);
        Assert.True(page.Closing);
        Assert.Equal(GameMode.Backdrop, session.Mode);
        Assert.Equal(PressOutcome.Ignored, session.Press(MenuAction.Accept));
        var ticks = 0;
        while (session.Mode == GameMode.Backdrop && ticks++ < 120)
            Assert.Equal(SessionStep.Held, Tick(session));
        Assert.Null(trek.Backdrop);
        Assert.Equal(GameMode.Trek, session.Mode);
        Assert.InRange(ticks, 2, 120);
    }

    [Fact]
    public void ASignsPagesTurnWithAInTheBoxAndStartBringsUpTheShortPause()
    {
        var (session, host) = Start();
        var trek = session.Trek;
        var sign = Data.Set.All<ScriptRecord>(RecordTypes.Script).First(d => d.Mode == ScriptMode.Sign
            && Data.Of<ScriptObject>().Any(o => o.Object.Plays == d.Id));
        trek.ShowBackdrop(sign);
        Assert.Equal(GameMode.Conversation, session.Mode);
        Assert.NotNull(trek.Box.Layout);
        Assert.Null(trek.Backdrop);
        // Start doesn't reach the box: a sign's a conversation, and Start brings up the short pause over it.
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Start));
        Assert.Equal(GameMode.ShortPause, session.Mode);
        for (var i = 0; i < 20; i++)
            Tick(session);
        session.Press(MenuAction.Start);
        for (var i = 0; i < 20 && session.ShortPause is not null; i++)
            Tick(session);
        Assert.Equal(GameMode.Conversation, session.Mode);
        Assert.Equal(PressOutcome.Ignored, session.Press(MenuAction.Details));

        var pages = 0;
        for (var i = 0; i < 20 && trek.Conversation is not null; i++)
        {
            var changes = host.ConversationChanges;
            Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Accept));
            Assert.True(host.ConversationChanges > changes);
            pages++;
        }
        Assert.Null(trek.Conversation);
        Assert.Equal(GameMode.Trek, session.Mode);
        Assert.InRange(pages, 1, 20);
    }

    [Fact]
    public void ACutScenesPressesReachItsBoxOnlyOnceItAccepts()
    {
        var (session, _) = Start();
        var ambush = Data.Set.Get<ScriptRecord>(RecordId.Parse("aidyn:script/0x0365"));
        var (_, map, dialogue) = Data.Of<ScriptObject>().First(d => d.Object.Plays == ambush.Id && d.Object.Stage is not null);
        session.Cue(ambush, new ScriptStart(dialogue.Marks, map.ObjectId(dialogue.Index)), dialogue.Stage!.Value);
        var step = SessionStep.Trek;
        for (var i = 0; i < 200 && step != SessionStep.CutSceneCued; i++)
            step = Tick(session);
        session.BeginCutScene();
        var scene = session.Scene!;
        Assert.Equal(GameMode.CutScene, session.Mode);
        // The screen fades in first: nothing reaches the box.
        Assert.False(scene.Accepts);
        Assert.Equal(PressOutcome.Ignored, session.Press(MenuAction.Accept));

        var ticks = 0;
        while (!(scene.Accepts && scene.Page is not null) && ticks++ < 1200)
            Tick(session);
        Assert.True(scene.Accepts && scene.Page is not null, "the cut-scene shows a page that takes presses");
        Assert.NotNull(scene.Box.Layout);
        var before = scene.Runner.Page;
        // Start doesn't reach the box: it brings up the short pause, which Start closes again.
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Start));
        Assert.Equal(GameMode.ShortPause, session.Mode);
        for (var i = 0; i < 20; i++)
            Tick(session);
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Start));
        for (var i = 0; i < 20 && session.ShortPause is not null; i++)
            Tick(session);
        Assert.Equal(GameMode.CutScene, session.Mode);
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Accept));
        Assert.True(scene.Runner.Page != before || scene.Runner.Status != ScriptStatus.Showing, "A moved the script on");
    }

    [Fact]
    public void ACinematicSkipsOnBAndTheCreditsOnAToo()
    {
        var (session, _) = Start("G14", 40, 40);
        var cinematic = Data.Set.Get<CinematicRecord>(RecordId.Decimal(RecordTypes.Cinematic, 0));
        session.PlayCinematic(cinematic, fromTheatre: true);
        var player = session.Cinematic!.Player;
        for (var i = 0; i < 10; i++)
            Tick(session);
        // A cinematic takes every press; B skips it at once (Start brings up the short pause, whose Skip skips it), and it ends soon after.
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Accept));
        Assert.False(player.Skipped);
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Back));
        Assert.True(player.Skipped);
        for (var i = 0; i < 10 && session.Mode == GameMode.Cinematic; i++)
            Tick(session);
        Assert.Equal(GameMode.Trek, session.Mode);

        // The credits take every press too, and A, B or Start ends them.
        session.MenuClosed(PauseExit.Credits);
        Assert.Equal(GameMode.Credits, session.Mode);
        for (var i = 0; i < 10; i++)
            Tick(session);
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Down));
        Assert.Equal(GameMode.Credits, session.Mode);
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Accept));
        Assert.Equal(SessionStep.Credits, Tick(session));
        Assert.Equal(GameMode.Trek, session.Mode);
    }

    /// <summary>Opens the pause menu with Start and ticks until the scroll has unrolled and it takes presses.</summary>
    private static int OpenMenu(GameSession session)
    {
        Assert.Equal(PressOutcome.MenuOpened, session.Press(MenuAction.Start));
        var ticks = 0;
        while (!session.Menu.Taking && ticks++ < 60)
            Assert.Equal(SessionStep.Held, Tick(session));
        Assert.True(session.Menu.Taking);
        return ticks;
    }

    /// <summary>Ticks until the menu has rolled up and the session says so.</summary>
    private static void TickUntilMenuClosed(GameSession session)
    {
        var step = SessionStep.Held;
        for (var i = 0; i < 300 && step == SessionStep.Held; i++)
            step = Tick(session);
        Assert.Equal(SessionStep.MenuClosed, step);
        Assert.False(session.Menu.IsOpen);
    }

    [Fact]
    public void StartOpensTheMenuWhichUnrollsChangesTabAndRollsUpOnB()
    {
        var (session, host) = Start("G14", 40, 40);
        Tick(session);
        var menu = session.Menu;
        var sounds = session.Game.Sounds!.Menu;
        Assert.Equal(PressOutcome.MenuOpened, session.Press(MenuAction.Start));
        Assert.Equal((GameMode.Menu, true, PauseTab.System, PauseScrollPhase.Darkening), (session.Mode, menu.IsOpen, menu.Tab, menu.Scroll.Phase));
        // Nothing reaches the menu while it opens: B is swallowed, and the menu stays.
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Back));
        Assert.True(menu.IsOpen);
        // The world darkens over 13 frames, then the scroll unrolls, in no time without its actor, and the menu takes presses.
        var ticks = 0;
        while (!menu.Taking && ticks++ < 60)
            Assert.Equal(SessionStep.Held, Tick(session));
        Assert.InRange(ticks, 13, 16);
        // The scroll's unrolling plays a tab's sound, back on System.
        Assert.Equal([sounds.TabBack], host.Sounds);
        Assert.Contains(host.Cues, c => c is ScrollPlayCue { Cue.Request: not 0 });

        // R slides to the Party tab over 32 frames, with its sound, and presses wait while it slides.
        host.Cues.Clear();
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.TabNext));
        Assert.Equal((PauseTab.Party, true), (menu.Tab, menu.Sliding));
        var cursor = menu.Window.Menu.Inventory.Cursor;
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Down));
        Assert.Equal(cursor, menu.Window.Menu.Inventory.Cursor);
        ticks = 0;
        while (menu.Sliding && ticks++ < 100)
            Tick(session);
        Assert.Equal(32, ticks);
        Assert.Equal([sounds.TabForward], host.Sounds);
        // Once there, down moves the Party tab's cursor, with the cursor's sound once.
        host.Cues.Clear();
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Down));
        Assert.Equal([sounds.Cursor], host.Sounds);
        // Z and R turn the slide round or send it on, and it takes no longer than one tab from the last press.
        session.Press(MenuAction.TabPrevious);
        for (var i = 0; i < 8; i++)
            Tick(session);
        session.Press(MenuAction.TabNext);
        ticks = 0;
        while (menu.Sliding && ticks++ < 100)
            Tick(session);
        Assert.Equal((PauseTab.Party, 8), (menu.Tab, ticks));
        // Held, up and down repeat on the Party tab, but left and right don't change its lists over and over.
        Assert.Equal((true, false), (menu.HoldRepeats(MenuAction.Down), menu.HoldRepeats(MenuAction.Left)));
        session.Press(MenuAction.TabPrevious);
        while (menu.Sliding)
            Tick(session);
        session.Press(MenuAction.TabNext);
        session.Press(MenuAction.TabNext);
        ticks = 0;
        while (menu.Sliding && ticks++ < 100)
            Tick(session);
        Assert.Equal((PauseTab.World, 32), (menu.Tab, ticks));
        session.Press(MenuAction.TabPrevious);
        while (menu.Sliding)
            Tick(session);
        // R again to the World tab, and once more does nothing: there's no tab past it, and no wrap.
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.TabNext));
        while (menu.Sliding)
            Tick(session);
        Assert.Equal(PauseTab.World, menu.Tab);
        session.Press(MenuAction.TabNext);
        Assert.Equal((PauseTab.World, false), (menu.Tab, menu.Sliding));
        // Its cursor has the menu's sound alone.
        host.Cues.Clear();
        session.Press(MenuAction.Down);
        session.Press(MenuAction.Up);
        Assert.Equal([sounds.Cursor, sounds.Cursor], host.Sounds);

        // B rolls the scroll up, with the closing slide's sound, back from World, then B's own; the session says when it has closed.
        host.Cues.Clear();
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Back));
        Assert.Equal(PauseScrollPhase.Rolling, menu.Scroll.Phase);
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Start));
        TickUntilMenuClosed(session);
        Assert.Equal([sounds.TabBack, sounds.Back], host.Sounds);
        Assert.Equal(GameMode.Trek, session.Mode);
        // The menu remembers its tab, and opens there again.
        Assert.Equal(PauseTab.World, menu.Remembered);
        OpenMenu(session);
        Assert.Equal(PauseTab.World, menu.Tab);
    }

    [Fact]
    public void APopupTakesThePressesWithTheMenusSoundsAndAParchmentPlaysItsOwn()
    {
        var (session, host) = Start("G14", 40, 40);
        Tick(session);
        OpenMenu(session);
        var menu = session.Menu;
        var sounds = session.Game.Sounds!.Menu;
        session.Press(MenuAction.TabNext);
        while (menu.Sliding)
            Tick(session);
        Assert.NotNull(menu.Window.Details());

        // C-down is silent, and the details play their own as they open; under them, the menu's play as ever, where 1.0's
        // are silent, the user's choice.
        host.Cues.Clear();
        session.Press(MenuAction.Details);
        Assert.Equal([sounds.TabBack], host.Sounds);
        for (var i = 0; i < 10; i++)
            Tick(session);
        host.Cues.Clear();
        session.Press(MenuAction.Down);
        session.Press(MenuAction.Accept);
        Assert.Equal([sounds.Cursor, sounds.Accept], host.Sounds);
        host.Cues.Clear();
        // Let go, they play their closing.
        session.Press(MenuAction.DetailsRelease);
        for (var i = 0; i < 10; i++)
            Tick(session);
        Assert.Equal([sounds.TabForward], host.Sounds);

        // A message closes on A with A's sound.
        menu.Window.Overlay.Say("A message.");
        for (var i = 0; i < 10; i++)
            Tick(session);
        host.Cues.Clear();
        session.Press(MenuAction.Accept);
        for (var i = 0; i < 10; i++)
            Tick(session);
        Assert.Null(menu.Window.Overlay.Message);
        Assert.Equal([sounds.Accept], host.Sounds);
        host.Cues.Clear();
        // With nothing up, the list's cursor sounds the same, once.
        session.Press(MenuAction.Down);
        Assert.Equal([sounds.Cursor], host.Sounds);
    }

    [Fact]
    public void TheSystemTabsHelpRollsTheMenuUpIntoTheHelpMenu()
    {
        var (session, _) = Start("G14", 40, 40);
        Tick(session);
        OpenMenu(session);
        var menu = session.Menu;
        var system = menu.System;
        var help = system.Items.Rows.ToList().IndexOf(SystemItem.Help);
        Assert.True(help > 0);
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Down));
        Assert.Equal(1, system.Items.Cursor);
        while (system.Items.Cursor < help)
            session.Press(MenuAction.Down);
        // Help rolls the menu up as closing does, and the help menu's page opens once it has.
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Accept));
        Assert.Equal(PauseScrollPhase.Rolling, menu.Scroll.Phase);
        TickUntilMenuClosed(session);
        Assert.Equal(GameMode.Backdrop, session.Mode);
        Assert.NotNull(session.Trek.Backdrop);
        Assert.Equal(Ids.Script(0x054B), session.Trek.Conversation!.Runner.Script.Id);
        // The help menu's B leaves it, and its page fades out into trek.
        for (var i = 0; i < 5 && session.Trek.Conversation is not null; i++)
            session.Press(MenuAction.Back);
        for (var i = 0; i < 120 && session.Mode == GameMode.Backdrop; i++)
            Tick(session);
        Assert.Equal(GameMode.Trek, session.Mode);
    }

    [Fact]
    public void AHeldDirectionRepeatsTheMenusCursorAfterThirtyTicksThenEveryFive()
    {
        var (session, host) = Start("G14", 40, 40);
        Tick(session);
        OpenMenu(session);
        var items = session.Menu.System.Items;
        var sounds = session.Game.Sounds!.Menu;
        // The press itself moves the cursor; the hold then repeats it on the original's ticks, with the cursor's sound each time.
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Down));
        session.Stick.Press(MenuAction.Down);
        host.Cues.Clear();
        var moves = new List<int>();
        for (var tick = 1; tick <= 40; tick++)
        {
            var before = items.Cursor;
            Tick(session);
            if (items.Cursor != before)
                moves.Add(tick);
        }
        Assert.Equal([30, 35, 40], moves);
        Assert.Equal([sounds.Cursor, sounds.Cursor, sounds.Cursor], host.Sounds);
        // Let go, and nothing more repeats.
        session.Stick.Release(MenuAction.Down);
        var cursor = items.Cursor;
        for (var tick = 0; tick < 20; tick++)
            Tick(session);
        Assert.Equal(cursor, items.Cursor);
    }

    [Fact]
    public void TheListsSlideWithTheirSoundOnThePartyTabInTrainingAndAfterABattleButTheLootWindowIsSilent()
    {
        var (session, host) = Start("G14", 40, 40);
        Tick(session);
        var menu = session.Menu;
        var page = session.Game.Sounds!.Menu.PageCursor;
        void Slides()
        {
            while (!menu.Taking)
                Tick(session);
            foreach (var way in new[] { MenuAction.Left, MenuAction.Right })
            {
                var list = menu.Window.Menu.List;
                host.Cues.Clear();
                session.Press(way);
                Assert.NotEqual(list, menu.Window.Menu.List);
                Assert.Equal([page], host.Sounds);
                // A press while they slide sends them on, with its sound.
                list = menu.Window.Menu.List;
                session.Press(way);
                Assert.NotEqual(list, menu.Window.Menu.List);
                Assert.Equal([page, page], host.Sounds);
                while (menu.Window.Menu.Strip.Moving)
                    Tick(session);
            }
        }
        void Close()
        {
            menu.CloseNow();
            Tick(session);
            Assert.Equal(GameMode.Trek, session.Mode);
        }

        session.OpenMenu(PauseTab.Party);
        Slides();
        Close();

        var trainer = Data.Set.All<EntityRecord>(RecordTypes.Entity)
            .Select(e => Core.Characters.Trainer.Of(e, session.Game.Rules, Data.Set)).First(t => t is not null)!;
        menu.OpenTraining(trainer);
        Assert.IsType<TrainingMenu>(menu.Window);
        Slides();
        Close();

        // The loot window's two lists both show, as a shop's do: the stick goes from one to the other, in silence.
        session.OpenLoot(new ItemPile(session.Game.Party.Inventory.Catalog), gold: 0);
        while (!menu.Taking)
            Tick(session);
        host.Cues.Clear();
        session.Press(MenuAction.Left);
        session.Press(MenuAction.Right);
        Assert.Empty(host.Sounds);
        Close();

        var (battle, _, _) = RatBattle(session, host);
        foreach (var rat in battle.Combatants.Where(c => c.Hostile).ToList())
            Kill(battle, rat);
        Assert.True(battle.Skip());
        Assert.Equal(SessionStep.CombatOver, TickUntil(session, SessionStep.CombatOver));
        session.EndBattle();
        Assert.IsType<PostBattleMenu>(menu.Window);
        Slides();
    }

    [Fact]
    public void TheMenuRemembersTheMemberLastShownInEveryPartyWindowButStartsTheListAfresh()
    {
        var (session, _) = Start("G14", 40, 40);
        var game = session.Game;
        Assert.True(game.AddMember(RecordId.Hex(RecordTypes.Entity, 0x0240)));
        Tick(session);
        // Her joining's journal entry is told on the next trek tick (the user's choice), which A closes.
        Assert.Equal(TestRoms.JournalNotice, session.Trek.Use.Popup?.Body?.Text);
        session.Trek.Use.Accept();
        var menu = session.Menu;
        Assert.Equal(0, menu.Member);

        // C-left on the Party tab shows Brenna; the menu opens on her again, on the inventory's top row.
        session.OpenMenu(PauseTab.Party);
        for (var i = 0; i < 60 && !menu.Taking; i++)
            Tick(session);
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.MemberLeft));
        Assert.Equal(1, menu.Member);
        for (var i = 0; i < 30; i++)
            Tick(session);
        session.Press(MenuAction.Down);
        menu.CloseNow();
        Assert.Equal(SessionStep.MenuClosed, Tick(session));
        Assert.Equal(1, menu.Member);
        session.OpenMenu();
        Assert.Equal((PauseTab.Party, 1, PartyList.Inventory, 0),
            (menu.Tab, menu.Party.Member, menu.Party.List, menu.Party.Inventory.Cursor));
        menu.CloseNow();
        Tick(session);

        // The loot window opens on her too, and keeps her.
        session.OpenLoot(new ItemPile(game.Party.Inventory.Catalog), gold: 0);
        Assert.Equal(1, menu.Window.Menu.Member);
        menu.CloseNow();
        Tick(session);
        Assert.Equal(1, menu.Member);

        // Should she leave, it steps back to Alaron's slot, and keeps that.
        game.Party.Remove(RecordId.Hex(RecordTypes.Entity, 0x0240));
        session.OpenMenu(PauseTab.Party);
        Assert.Equal((0, 0), (menu.Party.Member, menu.Member));
        menu.CloseNow();
        Tick(session);
    }

    [Fact]
    public void TheLootWindowOpensTheMenuLockedOnThePartyTabAndBClosesItToTrek()
    {
        var (session, host) = Start("G14", 40, 40);
        Tick(session);
        var menu = session.Menu;
        session.OpenLoot(new ItemPile(session.Game.Party.Inventory.Catalog), gold: 5);
        Assert.Equal((GameMode.Menu, PauseTab.Party, true), (session.Mode, menu.Tab, menu.TabsLocked));
        Assert.IsType<BarterMenu>(menu.Window);
        // The coins sound a second after the window is built, once the world has darkened (BarterMenu.BarterMenu).
        bool Coins() => host.Cues.Any(c => c is MenuSoundCue { Sound: { Delay: Core.Audio.OneShot.MenuTicks } s } && s.Sequence == session.Game.Sounds!.GoldGained);
        Assert.False(Coins());
        var ticks = 0;
        while (!menu.Scroll.ShowsMenu && ticks++ < 60)
            Tick(session);
        Assert.True(Coins());
        while (!menu.Taking && ticks++ < 120)
            Tick(session);
        Assert.True(menu.Taking);
        // The tabs can't be changed, and B leaves an empty pile at once.
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.TabPrevious));
        Assert.Equal((PauseTab.Party, false), (menu.Tab, menu.Sliding));
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Back));
        TickUntilMenuClosed(session);
        Assert.Equal(GameMode.Trek, session.Mode);
        // Locked tabs aren't remembered.
        Assert.Equal(PauseTab.System, menu.Remembered);
    }

    /// <summary>Opens the loot window on herbs and spice the party holds nearly 99 of, and ticks until it takes presses.</summary>
    private static (RecordId Herb, RecordId Spice) NearlyFullOfHerbsAndSpice(GameSession session)
    {
        var inventory = session.Game.Party.Inventory;
        var rules = inventory.Catalog.Rules;
        inventory.Add(rules.Herb, 95 - inventory.Count(rules.Herb));
        inventory.Add(rules.Spice, 97 - inventory.Count(rules.Spice));
        return (rules.Herb, rules.Spice);
    }

    /// <summary>Takes each item's row with A, then B and Yes to leave what's left, and ticks until the menu has closed.</summary>
    private static void TakeEachThenLeaveTheRest(GameSession session, params RecordId[] items)
    {
        var menu = session.Menu;
        var loot = Assert.IsType<BarterMenu>(menu.Window);
        foreach (var item in items)
        {
            loot.Point(pile: true, loot.Pile.Rows.Select((r, i) => (r, i)).Single(e => e.r.Item.Id == item).i);
            Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Accept));
            Assert.Null(loot.Message);
        }
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Back));
        Assert.NotNull(loot.Choice);
        Assert.Equal(0, loot.Choice!.Choices.Cursor);
        // "Yes, leave them." rolls the scroll up as B on an empty pile does (BarterMenu.LeaveItems, 0x8003d5f4: PauseMenu.CloseToTrek).
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Accept));
        Assert.Equal(PauseScrollPhase.Rolling, menu.Scroll.Phase);
        TickUntilMenuClosed(session);
    }

    /// <summary>
    /// A container's loot window, with more herbs and spice than fit under 99: taking each fills the party's stack and leaves the
    /// rest, and "Yes, leave them." closes the window to trek, the rest lost.
    /// </summary>
    [Fact]
    public void LeavingWhatDidntFitUnderNinetyNineClosesTheLootWindowToTrek()
    {
        var (session, _) = Start("G14", 40, 40);
        Tick(session);
        var (herb, spice) = NearlyFullOfHerbsAndSpice(session);
        var pile = new ItemPile(session.Game.Party.Inventory.Catalog);
        pile.Add(herb, 10);
        pile.Add(spice, 10);
        session.OpenLoot(pile, gold: 0);
        while (!session.Menu.Taking)
            Tick(session);

        TakeEachThenLeaveTheRest(session, herb, spice);

        Assert.Equal(GameMode.Trek, session.Mode);
        Assert.Equal((99, 99), (session.Game.Party.Inventory.Count(herb), session.Game.Party.Inventory.Count(spice)));
        Assert.Equal(14, pile.Stacks.Sum(s => s.Quantity));
    }

    /// <summary>
    /// The user's Chaos Island battle: the post-battle window closes into the loot, which offers more herbs and spice than fit under
    /// 99; taking part of each and choosing "Yes, leave them." ends the windows, and trek comes back.
    /// </summary>
    [Fact]
    public void LeavingWhatDidntFitUnderNinetyNineEndsThePostBattleWindows()
    {
        var (session, host) = Start();
        var (battle, _, _) = RatBattle(session, host);
        foreach (var rat in battle.Combatants.Where(c => c.Hostile).ToList())
            Kill(battle, rat);
        Assert.True(battle.Skip());
        Assert.Equal(SessionStep.CombatOver, TickUntil(session, SessionStep.CombatOver));
        var (herb, spice) = NearlyFullOfHerbsAndSpice(session);
        var spoils = battle.Spoils!;
        spoils.Loot.Add(herb, 10);
        spoils.Loot.Add(spice, 10);
        session.EndBattle();
        var menu = session.Menu;
        while (!menu.Taking)
            Assert.Equal(SessionStep.Held, Tick(session));
        Assert.IsType<PostBattleMenu>(menu.Window);
        // B closes the post-battle window into the loot.
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Back));
        while (menu.Swapping)
            Assert.Equal(SessionStep.Held, Tick(session));
        host.Transitions.Clear();

        TakeEachThenLeaveTheRest(session, herb, spice);

        Assert.Equal([typeof(Transition.ResumeTrek)], host.Transitions.Select(t => t.GetType()));
        Assert.Null(session.PostBattle);
        Assert.Equal(GameMode.Trek, session.Mode);
        Assert.Equal((99, 99), (session.Game.Party.Inventory.Count(herb), session.Game.Party.Inventory.Count(spice)));
    }
}
