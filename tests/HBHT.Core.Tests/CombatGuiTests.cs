using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>
/// What the battle screen says (<c>combatgui.cpp</c> and the radar): whose portrait has which place, how each stands and whose line the log has, checked against 1.0's code. Where it's drawn is
/// its menu's (Rom.Tests' <c>BattleScreenMenuTests</c>), by the values that <see cref="Menus.BattleModelTests"/> checks. Checkpoint 02's RAM checks the portraits and the radar in Rom.Tests' <c>BattleCheckpointTests</c>.
/// </summary>
public sealed class CombatGuiTests
{
    // Fighters' entities are 0x2000 + their slot: two members, four enemies on the field and two reserves.
    private static readonly RecordId[] Party = [Entity(0x2000), Entity(0x2001)];
    private static readonly RecordId[] Enemies = [.. Enumerable.Range(2, 6).Select(i => Entity(0x2000 + i))];

    private static Battle Fight() => BattleFixtures.Create(2, 4, [.. Enumerable.Range(0, 6).Select(s => BattleFixtures.Fighter(s, 15))]);

    private const int Slide = 60;

    /// <summary>The screen for the fight, every combatant's portrait in its frame and the reserves in theirs, slid in.</summary>
    private static CombatGui Screen(Battle battle, int settle = Slide)
    {
        var gui = new CombatGui(Party, Enemies);
        for (var slot = 0; slot < 6; slot++)
            gui.Assign(Entity(0x2000 + slot), slot, enemy: slot >= 2);
        Settle(gui, battle, settle);
        return gui;
    }

    private static void Settle(CombatGui gui, Battle battle, int ticks = Slide)
    {
        for (var i = 0; i < ticks; i++)
            gui.Tick(battle);
    }

    [Fact]
    public void SomeoneInNeitherListTakesASparePlaceUnderTheParty()
    {
        // Two spares under a party of four, not there until someone in neither list takes one.
        var gui = new CombatGui([.. Enumerable.Range(0, 4).Select(i => Entity(0x2000 + i))], [.. Enumerable.Repeat(Entity(0x026E), 10)]);
        Assert.Equal(new CombatPlaces(4, 0, 10), gui.Places);
        gui.Assign(Entity(0x0300), 11, enemy: true);
        Assert.Equal(new CombatPlaces(4, 1, 10), gui.Places);
        var summoned = gui.Portraits[4];
        Assert.Equal((Entity(0x0300), PortraitState.Enemy, new CombatPlace(true, 4), true), (summoned.Entity, summoned.State, summoned.Place, summoned.Spare));
    }

    [Fact]
    public void CombatantsTakeTheirSidesFramesAndTheReservesTheSmallOnesOnTheFirstTick()
    {
        var battle = Fight();
        var gui = Screen(battle);

        Assert.Equal([PortraitState.Party, PortraitState.Party, PortraitState.Placeholder, PortraitState.Placeholder,
            PortraitState.Enemy, PortraitState.Enemy, PortraitState.Enemy, PortraitState.Enemy, PortraitState.Waiting, PortraitState.Waiting],
            gui.Portraits.Select(p => p.State));
        CombatPlace?[] places = [new(true, 0), new(true, 1), null, null, .. Enumerable.Range(0, 6).Select(i => (CombatPlace?)new CombatPlace(false, i))];
        Assert.Equal(places, gui.Portraits.Select(p => p.Place));
        Assert.All(gui.Portraits.Where(p => p.Place is not null), p => Assert.Equal(0, p.Moves.Single().At));
    }

    [Fact]
    public void TheDeadKeepTheirFramesUnderASkullUntilAReserveTakesTheirPlace()
    {
        var battle = Fight();
        var gui = Screen(battle);
        Assert.Null(gui.Portraits[5].DownAt);
        gui.MarkGone(3);
        Assert.Equal((PortraitState.Fallen, gui.Ticks), (gui.Portraits[5].State, gui.Portraits[5].DownAt));
        Settle(gui, battle);

        // The first reserve joins in the dead one's slot: they swap frames, and the dead one is out of the fight.
        gui.Assign(Enemies[4], 3, enemy: true);
        Assert.Equal((PortraitState.Enemy, new CombatPlace(false, 1)), (gui.Portraits[8].State, gui.Portraits[8].Place));
        Assert.Equal((PortraitState.Gone, new CombatPlace(false, 4)), (gui.Portraits[5].State, gui.Portraits[5].Place));
        Assert.Equal((gui.Ticks, gui.Ticks), (gui.Portraits[8].Moves[^1].At, gui.Portraits[5].Moves[^1].At));
    }

    [Fact]
    public void TheFledStayInTheirPlaces()
    {
        var battle = Fight();
        var gui = Screen(battle);

        gui.MarkGone(4, fled: true);
        gui.MarkReserveFled(Enemies[5]);
        gui.Tick(battle);

        Assert.True(gui.Portraits[6] is { State: PortraitState.Fallen, Fled: true, DownAt: not null });
        Assert.True(gui.Portraits[9] is { State: PortraitState.Gone, Fled: true, DownAt: not null });
    }

    [Fact]
    public void TheTargetSetsMarkThePortraitsAndThoseChosenOnlyWhileATargetIs()
    {
        var battle = Fight();
        var gui = Screen(battle);
        TargetMarks FrameOf(int slot) => gui.Portraits.Single(p => p.Slot == slot).Marks;

        // An attack's candidates and a spell's, whichever side they're on.
        battle.TargetsA.Mark(2, selected: true);
        battle.TargetsA.Mark(3, selected: false);
        battle.TargetsB.Mark(0, selected: true);
        battle.TargetsA.Mark(4, selected: false);
        battle.TargetsB.Mark(4, selected: false);
        gui.Tick(battle);
        Assert.Equal(TargetMarks.AttackCandidate, FrameOf(2));
        Assert.Equal(TargetMarks.AttackCandidate, FrameOf(3));
        Assert.Equal(TargetMarks.SpellCandidate, FrameOf(0));
        Assert.Equal(TargetMarks.AttackCandidate | TargetMarks.SpellCandidate, FrameOf(4));
        Assert.Equal((TargetMarks)0, FrameOf(1));

        // Aiming an attack (state 9) or a flask (18) has set A's selected; a spell (10) or its area (11) set B's.
        In(CombatState.TargetAttack);
        Assert.Equal(TargetMarks.AttackCandidate | TargetMarks.AttackSelected, FrameOf(2));
        Assert.Equal(TargetMarks.SpellCandidate, FrameOf(0));
        In(CombatState.PlaceArea);
        Assert.Equal(TargetMarks.AttackCandidate, FrameOf(2));
        Assert.Equal(TargetMarks.SpellCandidate | TargetMarks.SpellSelected, FrameOf(0));

        // The dead have none.
        gui.MarkGone(3);
        gui.Tick(battle);
        Assert.Equal((TargetMarks)0, FrameOf(3));

        void In(CombatState state)
        {
            typeof(Battle).GetProperty(nameof(Battle.State))!.SetValue(battle, state);
            gui.Tick(battle);
        }
    }

    /// <summary>What Sense Aura has told is known of that one for as long as the battle goes on, and the next turn is the round's next of those who can take one.</summary>
    [Fact]
    public void WhatsKnownOfAnEnemyStaysSoAndTheNextTurnIsOneThatCanBeTaken()
    {
        var battle = Fight();
        var gui = Screen(battle);
        gui.Reveal(3);
        gui.MarkGone(3);
        Assert.Equal([5], gui.Portraits.Where(p => p.Known).Select(p => p.Index));
        battle.Order.Build(battle, new Rng.Lcg(7));
        var turns = battle.Order.Turns;
        Assert.Equal(turns[1], battle.Order.Next(battle));
        battle.Slots[turns[1]]!.Sheet.TakeDamage(1000);
        Assert.Equal(turns.Skip(2).First(t => t != turns[1]), battle.Order.Next(battle));
        battle.Order.Now = turns.Count - 1;
        Assert.Null(gui.Snapshot(battle).Next);
    }

    /// <summary>What a recording keeps shares its portraits from tick to tick while none changes, so a tick of standing about costs next to nothing.</summary>
    [Fact]
    public void ASnapshotSharesItsPortraitsWhileNoneChanges()
    {
        var battle = Fight();
        var gui = Screen(battle);
        var one = gui.Snapshot(battle);
        gui.Tick(battle);
        var two = gui.Snapshot(battle);
        Assert.Same(one.Portraits, two.Portraits);
        Assert.Equal(one.Ticks + 1, two.Ticks);
        battle.Slots[2]!.Sheet.TakeDamage(1);
        var hurt = gui.Snapshot(battle);
        Assert.Equal(one.InPlay(2)!.Value.Health!.Value.Now - 1, hurt.InPlay(2)!.Value.Health!.Value.Now);
        Assert.Equal(one.InPlay(2)!.Value.Health!.Value.Most, one.InPlay(2)!.Value.Health!.Value.Now);
    }

    [Fact]
    public void TheLogBoxShowsALineAtOnceAndAQueuedOneAtTheFlush()
    {
        var log = new CombatLog();
        Assert.Equal(" ", log.Text);
        log.Show("Brenna begins action");
        log.Show("Brenna attacks Giant Rat");
        log.Queue("Giant Rat loses 4 hit points");
        log.Queue("Giant Rat killed");
        Assert.Equal("Brenna attacks Giant Rat", log.Text);
        log.Flush();
        Assert.Equal("Giant Rat killed", log.Text);

        // Banish's third line comes up in place of the queued one.
        log.Queue("Rheda casts Banishing");
        log.QueueThird("Skeleton banished");
        log.Flush();
        Assert.Equal("Skeleton banished", log.Text);
        Assert.Equal("Skeleton banished", log.Queued);
        Assert.False(log.ThirdWaiting);

        // A reserve fleeing as it comes holds the box on its line for a second, then the shown one comes back.
        log.HoldOn("Enemy reinforcements flee");
        Assert.Equal("Enemy reinforcements flee", log.Text);
        for (var i = 1; i < CombatLog.HoldTicks; i++)
            Assert.True(log.StepHold());
        Assert.False(log.StepHold());
        Assert.Equal("Skeleton banished", log.Text);

        // Locked as the party falls, nothing changes it.
        log.Lock("The party is incapacitated...", null);
        log.Show("Giant Rat begins action");
        Assert.Equal("The party is incapacitated...", log.Text);

        var battle = Fight();
        battle.Write("Brenna begins action");
        Assert.Equal("Brenna begins action", battle.Lines.Text);
    }

}
