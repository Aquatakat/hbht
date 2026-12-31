using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>
/// The battle screen (<c>combatgui.cpp</c> and the radar), checked against 1.0's code and the user's capture
/// (<c>roms/combat.png</c>: Brenna's turn against four rats with six in reserve). Checkpoint 02's RAM checks the frames,
/// the portraits and the radar in Rom.Tests' <c>BattleCheckpointTests</c>.
/// </summary>
public sealed class CombatGuiTests
{
    // Fighters' entities are 0x2000 + their slot: two members, four enemies on the field and two reserves.
    private static readonly RecordId[] Party = [Entity(0x2000), Entity(0x2001)];
    private static readonly RecordId[] Enemies = [.. Enumerable.Range(2, 6).Select(i => Entity(0x2000 + i))];

    private static Battle Fight() => BattleFixtures.Create(2, 4, [.. Enumerable.Range(0, 6).Select(s => BattleFixtures.Fighter(s, 15))]);

    /// <summary>The screen for the fight, every combatant's portrait in its frame and the reserves in theirs, slid in.</summary>
    private static CombatGui Screen(Battle battle, int settle = CombatScreenLayout.TweenTicks)
    {
        var gui = new CombatGui(Party, Enemies);
        for (var slot = 0; slot < 6; slot++)
            gui.Assign(Entity(0x2000 + slot), slot, enemy: slot >= 2);
        Settle(gui, battle, settle);
        return gui;
    }

    private static void Settle(CombatGui gui, Battle battle, int ticks = CombatScreenLayout.TweenTicks)
    {
        for (var i = 0; i < ticks; i++)
            gui.Tick(battle);
    }

    private static (int X, int Y, int Width, int Height) At(CombatGui gui, int portrait) => CombatScreenLayout.PortraitAt(gui.Portraits[portrait], gui.Ticks);

    private static Rgba? TintOf(CombatGui gui, int portrait) => CombatScreenLayout.Tint(gui.Portraits[portrait]);

    private static CombatScreen Draw(CombatGui gui, Battle battle, RadarAnchor radar = RadarAnchor.LogBox, int width = 320, int height = 240) =>
        CombatScreenLayout.Draw(gui.Snapshot(battle), Portrait, radar, width, height);

    private static RecordId? Portrait(RecordId entity) => RecordId.Hex(RecordTypes.Image, 0x0163);

    [Fact]
    public void TheFramesRunDownTheColumnsAndTheReservesAreSmallInTwoColumns()
    {
        // The capture: four rats large at x 21 (their bars at 47..49 from y 20, 48, 76, 104), the party at 270, and six
        // reserves small, four at x 21 and two at 35, from y 130.
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(new PortraitFrame(true, 270, 18 + 28 * i, 274, 20 + 28 * i), PortraitFrame.At(new CombatPlace(true, i)));
            Assert.Equal(new PortraitFrame(true, 21, 18 + 28 * i, 23, 20 + 28 * i), PortraitFrame.At(new CombatPlace(false, i)));
            var small = PortraitFrame.At(new CombatPlace(false, 4 + i));
            Assert.Equal(new PortraitFrame(false, 21, 130 + 12 * i, 22, 131 + 12 * i), small);
            Assert.Equal((11, 10, CombatScreenLayout.SmallFrame), (small.Width, small.Height, small.Image));
        }
        Assert.Equal((23, 23), (PortraitFrame.At(new CombatPlace(true, 0)).Width, PortraitFrame.At(new CombatPlace(true, 0)).Height));
        Assert.Equal([(35, 130, 36, 131), (35, 142, 36, 143)],
            new[] { 8, 9 }.Select(i => PortraitFrame.At(new CombatPlace(false, i))).Select(f => (f.FrameX, f.FrameY, f.X, f.Y)));

        // Two spares under a party of four, not there until someone in neither list takes one: at y 130, a large frame.
        var gui = new CombatGui([.. Enumerable.Range(0, 4).Select(i => Entity(0x2000 + i))], [.. Enumerable.Repeat(Entity(0x026E), 10)]);
        Assert.Equal(new CombatPlaces(4, 0, 10), gui.Places);
        gui.Assign(Entity(0x0300), 11, enemy: true);
        Assert.Equal(new CombatPlaces(4, 1, 10), gui.Places);
        var summoned = gui.Portraits[4];
        Assert.Equal((Entity(0x0300), PortraitState.Enemy, new CombatPlace(true, 4), true), (summoned.Entity, summoned.State, summoned.Place, summoned.Spare));
        Assert.Equal(130, PortraitFrame.At(summoned.Place!.Value).FrameY);
        Assert.Equal((160, 120, 32, 32), CombatScreenLayout.PortraitAt(summoned, gui.Ticks));
    }

    [Fact]
    public void APortraitSlidesFromTheMiddleIntoItsFrameOverASecond()
    {
        var battle = Fight();
        var gui = new CombatGui(Party, Enemies);
        gui.Assign(Party[0], 0, enemy: false);
        Assert.Equal((160, 120, 40, 40), At(gui, 0));

        for (var i = 0; i < 30; i++)
            gui.Tick(battle);
        // x in a straight line, y easing out (sin(πt/2)), the size easing in and out; each truncated.
        Assert.Equal((217, 49, 31, 31), At(gui, 0));

        for (var i = 0; i < 30; i++)
            gui.Tick(battle);
        Assert.Equal((274, 20, 23, 23), At(gui, 0));
        gui.Tick(battle);
        Assert.Equal((274, 20, 23, 23), At(gui, 0));
    }

    [Fact]
    public void APortraitGivenAnotherPlaceMidSlideGoesOnFromWhereItHadCome()
    {
        var battle = Fight();
        var gui = Screen(battle, settle: 1);
        for (var i = 1; i < 30; i++)
            gui.Tick(battle);
        // The first reserve, half way to its small frame, takes the place of one just dead, which goes to that small frame.
        var (joiner, dead) = (At(gui, 8), At(gui, 5));
        gui.MarkGone(3);
        gui.Assign(Enemies[4], 3, enemy: true);
        Assert.Equal((joiner, dead), (At(gui, 8), At(gui, 5)));
        Settle(gui, battle);
        Assert.Equal(((23, 48, 23, 23), (22, 131, 11, 10)), (At(gui, 8), At(gui, 5)));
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
        Assert.Equal([(22, 131, 11, 10), (22, 143, 11, 10)], new[] { At(gui, 8), At(gui, 9) });
    }

    [Fact]
    public void TheDeadKeepTheirFramesUnderASkullUntilAReserveTakesTheirPlace()
    {
        var battle = Fight();
        var gui = Screen(battle);
        Assert.Null(gui.Portraits[5].DownAt);
        gui.MarkGone(3);
        Assert.Equal((PortraitState.Fallen, gui.Ticks), (gui.Portraits[5].State, gui.Portraits[5].DownAt));
        byte Skull() => Draw(gui, battle).Portraits.Single(p => p.Image == CombatScreenLayout.SkullImage).Color.A;
        Assert.Equal(0, Skull());
        Settle(gui, battle, 30);
        Assert.Equal(127, Skull());
        Settle(gui, battle);
        Assert.Equal(255, Skull());
        Assert.Null(TintOf(gui, 5));

        // The first reserve joins in the dead one's slot: they swap frames, and the dead one is out of the fight.
        gui.Assign(Enemies[4], 3, enemy: true);
        Assert.Equal((PortraitState.Enemy, new CombatPlace(false, 1)), (gui.Portraits[8].State, gui.Portraits[8].Place));
        Assert.Equal((PortraitState.Gone, new CombatPlace(false, 4)), (gui.Portraits[5].State, gui.Portraits[5].Place));
        Settle(gui, battle);
        Assert.Equal((23, 48, 23, 23), At(gui, 8));
    }

    [Fact]
    public void TheFledHaveOrangeFrames()
    {
        var battle = Fight();
        var gui = Screen(battle);

        gui.MarkGone(4, fled: true);
        gui.MarkReserveFled(Enemies[5]);
        gui.Tick(battle);

        Assert.True(gui.Portraits[6] is { State: PortraitState.Fallen, Fled: true, DownAt: not null });
        Assert.True(gui.Portraits[9] is { State: PortraitState.Gone, Fled: true, DownAt: not null });
        // The party's two, then the enemies' by their places.
        Assert.Equal([4, 7], Draw(gui, battle).Frames.Index().Where(f => f.Item.Color == CombatScreenLayout.FledColor).Select(f => f.Index));
    }

    [Fact]
    public void TheTargetSetsTintTheFramesTheBrightOnesOnlyWhileATargetIsChosen()
    {
        var battle = Fight();
        var gui = Screen(battle);
        Rgba? FrameOf(int slot) => TintOf(gui, gui.Portraits.Single(p => p.Slot == slot).Index);

        // An attack's candidates are dim green, a spell's dim red, whichever side they're on; the spell's over the attack's.
        battle.TargetsA.Mark(2, selected: true);
        battle.TargetsA.Mark(3, selected: false);
        battle.TargetsB.Mark(0, selected: true);
        battle.TargetsA.Mark(4, selected: false);
        battle.TargetsB.Mark(4, selected: false);
        gui.Tick(battle);
        Assert.Equal(CombatScreenLayout.AttackCandidateColor, FrameOf(2));
        Assert.Equal(CombatScreenLayout.AttackCandidateColor, FrameOf(3));
        Assert.Equal(CombatScreenLayout.SpellCandidateColor, FrameOf(0));
        Assert.Equal(CombatScreenLayout.SpellCandidateColor, FrameOf(4));
        Assert.Null(FrameOf(1));

        // Aiming an attack (state 9) or a flask (18) brightens set A's selected; a spell (10) or its area (11) set B's.
        In(CombatState.TargetAttack);
        Assert.Equal(CombatScreenLayout.AttackSelectedColor, FrameOf(2));
        Assert.Equal(CombatScreenLayout.SpellCandidateColor, FrameOf(0));
        In(CombatState.PlaceArea);
        Assert.Equal(CombatScreenLayout.AttackCandidateColor, FrameOf(2));
        Assert.Equal(CombatScreenLayout.SpellSelectedColor, FrameOf(0));

        // The dead take no tint.
        gui.MarkGone(3);
        gui.Tick(battle);
        Assert.Null(FrameOf(3));

        void In(CombatState state)
        {
            typeof(Battle).GetProperty(nameof(Battle.State))!.SetValue(battle, state);
            gui.Tick(battle);
        }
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
    public void TheHpBarsSitBesideThePortraitsTheirColourFromGreenToRed()
    {
        var battle = Fight();
        var gui = Screen(battle);
        var rhedaMax = battle.Slots[1]!.Sheet.MaxHp;
        battle.Slots[1]!.Sheet.TakeDamage(rhedaMax / 2);
        battle.Slots[2]!.Sheet.TakeDamage(1000);

        var bars = Draw(gui, battle).HpBars;

        // Black behind, then the fill from the bottom: the party's 4 left of the portrait, an enemy's 24 right.
        Assert.Equal(new HudFill(270, 20, 3, 23, new Rgba(0, 0, 0, 255)), bars[0]);
        Assert.Equal(new HudFill(270, 20, 3, 23, new Rgba(0, 255, 0, 255)), bars[1]);
        var rheda = battle.Slots[1]!.Sheet;
        var fill = (int)(23 * ((float)rheda.Hp / rheda.MaxHp));
        Assert.Equal(new HudFill(270, 48 + 23 - fill, 3, fill, CombatScreenLayout.HpColor(rheda.Hp, rheda.MaxHp)), bars[3]);
        Assert.Equal(new HudFill(47, 20, 3, 23, new Rgba(0, 0, 0, 255)), bars[4]);
        // None left still shows a pixel.
        Assert.Equal(new HudFill(47, 42, 3, 1, new Rgba(255, 0, 0, 255)), bars[5]);
        // Reserves waiting have no bar.
        Assert.Equal(12, bars.Count);

        Assert.Equal(new Rgba(128, 127, 0, 255), CombatScreenLayout.HpColor(1, 2));
        Assert.Equal(new Rgba(0, 255, 0, 255), CombatScreenLayout.HpColor(30, 30));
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
    }

    [Fact]
    public void TheLogBoxsLineIsTheCapturesAndTheBoxFloatsAsTheConversationBoxDoes()
    {
        var box = CombatScreenLayout.LogBox("Brenna begins action", null, 320, 240);
        // The capture's text runs from x 76, its glyphs' rows from 190.
        Assert.Equal((76, 190, new ScreenRect(76, 190, 241, 230)), (box.Text.X, box.Text.Y, box.Text.Bounds));
        // Floating as the conversation box does, its border and portrait level with the box's top as that box has them.
        Assert.Equal((20, 180, 26, 186), (box.BorderX, box.BorderY, box.PortraitX, box.PortraitY));
        Assert.Equal(new ScreenRect(16, 180, 304, 228), box.Panel.Band);
        Assert.Equal((10, 12, 16, 16), (box.Panel.Top, box.Panel.Bottom, box.Panel.Left, box.Panel.Right));

        var battle = Fight();
        battle.Write("Brenna begins action");
        Assert.Equal("Brenna begins action", battle.Lines.Text);
    }

    [Fact]
    public void OnAWideScreenTheColumnsKeepToTheirCornersAndTheBoxFloatsAtTheBottomCentre()
    {
        var battle = Fight();
        var gui = Screen(battle);

        var inBox = Draw(gui, battle, RadarAnchor.LogBox, 640, 360);
        Assert.Equal((21f, 18f), (inBox.Frames.First(f => f.X < 320).X, inBox.Frames.First(f => f.X < 320).Y));
        Assert.Equal((270 + 320f, 18f), (inBox.Frames[0].X, inBox.Frames[0].Y));
        Assert.Equal((76 + 160, 190 + 120), (inBox.Log.Text.X, inBox.Log.Text.Y));
        Assert.Equal(new ScreenRect(176, 300, 464, 348), inBox.Log.Panel.Band);
        Assert.Equal((245 + 160f, 170 + 120f), (inBox.RadarRing.X, inBox.RadarRing.Y));

        var corner = Draw(gui, battle, RadarAnchor.Corner, 640, 360);
        Assert.Equal((245 + 320f, 170 + 120f), (corner.RadarRing.X, corner.RadarRing.Y));
    }

    [Fact]
    public void TheRadarTurnsSoTheCameraLooksUpItAndHoldsFarBodiesAtItsEdge()
    {
        // Looking along +X, a body 10 along +X is 5 up and one 10 along +Z is 5 right; one 100 out is held at 20.
        Assert.Equal((0, 5, false), CombatScreenLayout.RadarPlace(new Vector3(10, 0, 0), Vector2.UnitX));
        Assert.Equal((5, 0, false), CombatScreenLayout.RadarPlace(new Vector3(0, 3, 10), Vector2.UnitX));
        Assert.Equal((0, 20, true), CombatScreenLayout.RadarPlace(new Vector3(100, 0, 0), Vector2.UnitX));
        // Looking north (−Z), north is up and east (+X) right.
        Assert.Equal((0, 5, false), CombatScreenLayout.RadarPlace(new Vector3(0, 0, -10), -Vector2.UnitY));
        Assert.Equal((5, 0, false), CombatScreenLayout.RadarPlace(new Vector3(10, 0, 0), -Vector2.UnitY));
        // Truncated toward zero.
        Assert.Equal((-1, 0, false), CombatScreenLayout.RadarPlace(new Vector3(0, 0, -3.9f), Vector2.UnitX));
    }

    [Fact]
    public void TheRadarsPulseSwingsFromNothingToMinus150AndBackIn76Frames()
    {
        // A frame is two ticks.
        int After(int frames) => CombatScreenLayout.RadarPulse(2 * frames);
        Assert.Equal((0, 0, -4), (CombatScreenLayout.RadarPulse(0), CombatScreenLayout.RadarPulse(1), CombatScreenLayout.RadarPulse(2)));
        Assert.Equal((-148, -150, -2), (After(37), After(38), After(38 + 37)));
        Assert.Equal((0, -4), (After(76), After(77)));
    }

    /// <summary>
    /// A body past the radar's edge is half as bright; while a spell is aimed those it wouldn't take are halved too, and those it would throb.
    /// </summary>
    [Fact]
    public void TheRadarsDotsGoByWhoseTheyAreAndWhetherTheyreTargeted()
    {
        CombatRadarEntries Radar(bool aiming, int ticks = 0) => new(0, Vector3.Zero, Vector2.UnitX, aiming, ticks,
            [new(0, Vector3.Zero, RadarSide.Owner, false), new(1, new(10, 0, 0), RadarSide.Party, false), new(2, new(100, 0, 0), RadarSide.Others, true)]);
        Assert.Equal([new HudFill(274, 199, 2, 2, new(150, 150, 0, 164)), new HudFill(274, 194, 2, 2, new(0, 150, 0, 164)),
            new HudFill(274, 179, 2, 2, new(75, 0, 0, 164))], CombatScreenLayout.RadarDots(Radar(aiming: false)));
        Assert.Equal([new Rgba(75, 75, 0, 164), new Rgba(0, 75, 0, 164), new Rgba(67, 0, 0, 164)],
            CombatScreenLayout.RadarDots(Radar(aiming: true, ticks: 4)).Select(d => d.Color));
        Assert.Empty(CombatScreenLayout.RadarDots(null));
    }
}
