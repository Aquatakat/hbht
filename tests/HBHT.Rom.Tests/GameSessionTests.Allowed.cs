using HBHT.Core;
using HBHT.Core.Combat;
using HBHT.Core.Items;
using HBHT.Core.Trek;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>What the game refuses whoever asks, a menu or not: the session's own rules, asked with no menu between.</summary>
public sealed partial class GameSessionTests
{
    [Fact]
    public void TheGameIsSavedInTrekAndUnderItsMenuAndNowhereElse()
    {
        var folder = Directory.CreateTempSubdirectory("hbht-allowed-").FullName;
        try
        {
            var path = Path.Combine(folder, "a.json");
            var (session, _) = Start("G14", 40, 40);
            Tick(session);
            Assert.True(session.CanSave);
            Assert.Null(session.Save(path));
            Assert.True(File.Exists(path));
            File.Delete(path);
            session.OpenMenu();
            Assert.True(session.CanSave);
            session.MenuClosed(PauseExit.Close);

            void Refused()
            {
                Assert.False(session.CanSave);
                Assert.NotNull(session.Save(path));
                Assert.False(File.Exists(path));
            }

            // A container's loot, which a save would lose, with what must be taken in it.
            var pile = new ItemPile(session.Game.Party.Inventory.Catalog);
            pile.Add(session.Game.Party.Inventory.Catalog.All.First(i => i.Traits.MustTake).Id);
            session.OpenLoot(pile, 0);
            Refused();
            session.MenuClosed(PauseExit.Close);

            ScriptBattle(session, 0x046E);
            Refused();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// Trek's exits from a battle's pause only close it, back to the turn: no load, camp, help, credits, Theatre or restart, and no
    /// fleeing where the party can't.
    /// </summary>
    [Fact]
    public void ABattlesPauseRefusesTreksExits()
    {
        var (session, host) = Start();
        // A cut-scene's battle, which the party can't flee.
        var bear = Data.Set.Get<ChunkRecord>(ChunkRecord.ChunkOf(CaveBear)).Objects.OfType<EncounterObject>()
            .Single(o => o.Index == ChunkRecord.NumberOf(CaveBear)!.Value).Entity;
        var (place, terrain) = session.Trek.Here();
        session.CueBattle(BattleSetup.Scripted([bear], Battlefield.Chunk(1), 0, 0, cutScene: true, null) with { Place = place, Terrain = terrain });
        Assert.Equal(SessionStep.BattleCued, TickUntil(session, SessionStep.BattleCued, 200));
        session.BeginBattle();
        var battle = session.Battle!;
        for (var i = 0; i < 10_000 && !(battle.State == CombatState.Turn && !battle.Fade.Fading); i++)
            Tick(session);
        Assert.False(battle.CanFlee);
        var seen = Data.Set.Get<CinematicRecord>(RecordId.Decimal(RecordTypes.Cinematic, 0));
        session.Game.Flags.TrySet(seen.Done, true);
        foreach (var exit in new[] { PauseExit.LoadFrom("a.json"), PauseExit.Camp, PauseExit.Help, PauseExit.Credits, PauseExit.Theatre(seen),
                     PauseExit.Restart(Renderer.Mobile), PauseExit.Flee })
        {
            Assert.True(battle.Pause());
            for (var i = 0; i < 5; i++)
                Tick(session);
            Assert.Equal(GameMode.Menu, session.Mode);
            host.Transitions.Clear();
            session.MenuClosed(exit);
            Assert.Empty(host.Transitions);
            Assert.Equal((GameMode.Combat, CombatState.Turn), (session.Mode, battle.State));
        }
    }

    [Fact]
    public void TheTheatrePlaysOnlyWhatHasBeenSeen()
    {
        var (session, host) = Start();
        var unseen = Data.Set.Get<CinematicRecord>(RecordId.Decimal(RecordTypes.Cinematic, 3));
        Assert.False(session.Game.Flags.IsSet(unseen.Done));
        host.Transitions.Clear();
        session.MenuClosed(PauseExit.Theatre(unseen));
        Assert.Empty(host.Transitions);
        Assert.Null(session.Cinematic);
    }

    /// <summary>Camping is the terrain's to allow: the World tab and the camp itself ask the same.</summary>
    [Fact]
    public void CampingIsRefusedWhereTheTerrainForbidsItByTheTabAndTheCamp()
    {
        var (session, host) = Start("C05", 50, 50, 6);
        var place = session.Where().Place;
        Assert.False(Camping.Allowed(Data.Set, place));
        var tab = new WorldMenu(Data.Set, session.Game, TextLayout.Main(Data.Set), place, outdoors: false);
        tab.MoveCursor(-1);
        Assert.Null(tab.Accept());
        Assert.NotNull(tab.Message);
        session.MenuClosed(PauseExit.Camp);
        Assert.Equal(new Transition.Camp(CampOutcome.Refused), host.Transitions[^1]);
    }
}
