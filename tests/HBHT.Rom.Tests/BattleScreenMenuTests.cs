using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using HBHT.Rom.Engine;

namespace HBHT.Rom.Tests;

/// <summary>
/// The battle screen and the held menus, menus of the base game's (<see cref="BattleMenus"/>), against the user's captures: <c>roms/combat.png</c> (Brenna's turn against four rats with six in
/// reserve), <c>combat-cdown.png</c> and <c>combat-cup.png</c>.
/// </summary>
public sealed class BattleScreenMenuTests(Na10Import fixture)
{
    private PluginSet Set => fixture.Data.Set;

    /// <summary>A battle's screen that a test says each tick of.</summary>
    private sealed class Screen
    {
        public int Ticks { get; private set; }
        public CombatGuiFrame Gui { get; set; }
        public MenuRun Run { get; }

        public Screen(PluginSet set, CombatGuiFrame gui, int width = 320, int height = 240)
        {
            Gui = gui;
            Run = new MenuRun(set, new BattleModel(set, () => new(Gui with { Ticks = Ticks }, CombatState.Turn, null), () => Ticks), style: MenuStyles.For(set).Offered.First(s => s.Lines == height));
            Run.Resize(width, height);
            Run.Update();
        }

        public void Step(int ticks)
        {
            for (var i = 0; i < ticks; i++)
            {
                Ticks++;
                Run.Update();
            }
        }

        public MenuDrawn Of(string element, int row = -1) => Run.DrawnOf(Run.Pieces.ToList().FindIndex(p => p.Element == element && (row < 0 || p.Row == row)));
        public bool Has(string element, int row = -1) => Run.Pieces.Any(p => p.Element == element && (row < 0 || p.Row == row));
        public (float X, float Y, float W, float H) Image(string element, int row = -1) => Of(element, row).Image is var b ? (b.Left, b.Top, b.Width, b.Height) : default;
        public (float X, float Y, float W, float H) Box(string element, int row = -1) => Of(element, row).Box is var b ? (b.Left, b.Top, b.Width, b.Height) : default;
    }

    private static CombatPortrait Portrait(int index, bool isParty, int place, PortraitState state, int now = 20) => new(index, Ids.Entity(1), isParty, state)
    {
        Slot = index, Moves = [new(new(isParty, place), 0)], Health = state is PortraitState.Party or PortraitState.Enemy ? new(now, 20) : null,
    };

    private static CombatGuiFrame Frame(int party, int enemies, CombatRadarEntries? radar = null) => new(0, "Brenna begins action", Ids.Entity(1), new(party, 0, enemies),
        [.. Enumerable.Range(0, party).Select(i => Portrait(i, true, i, PortraitState.Party)), .. Enumerable.Range(0, enemies).Select(i => Portrait(party + i, false, i, i < Battle.OnField ? PortraitState.Enemy : PortraitState.Waiting))], radar);

    private static CombatGuiFrame Change(CombatGuiFrame frame, int index, Func<CombatPortrait, CombatPortrait> to) => frame with { Portraits = [.. frame.Portraits.Select(p => p.Index == index ? to(p) : p)] };

    /// <summary>The capture: four rats large at x 21 (their bars at 47 to 49), the party at 270, and six reserves small, four at x 21 and two at 35, from y 130; and on a wide screen each at its own side.</summary>
    [Fact]
    public void TheFramesRunDownTheColumnsAndTheReservesAreSmallInTwoColumns()
    {
        foreach (var (width, height) in new[] { (320, 240), (640, 360), (853, 480) })
        {
            var (screen, right, foot) = (new Screen(Set, Frame(4, 10), width, height), width - 320, height - 240);
            screen.Step(60);
            for (var i = 0; i < 4; i++)
            {
                Assert.Equal((270 + right, 18 + 28 * i, 28, 26), screen.Image("party_frame", i));
                Assert.Equal((274 + right, 20 + 28 * i, 23, 23), screen.Image("party_portrait", i));
                Assert.Equal((270 + right, 20 + 28 * i, 3, 23), screen.Box("party_bar", i));
                Assert.Equal((21, 18 + 28 * i, 28, 26), screen.Image("enemy_frame", i));
                Assert.Equal((23, 20 + 28 * i, 23, 23), screen.Image("enemy_portrait", i));
                Assert.Equal((47, 20 + 28 * i, 3, 23), screen.Box("enemy_bar", i));
                Assert.Equal((21, 130 + 12 * i, 14, 13), screen.Image("reserve_frame", 4 + i));
                Assert.Equal((22, 131 + 12 * i, 11, 10), screen.Image("enemy_portrait", 4 + i));
            }
            Assert.Equal([(35f, 130f), (35f, 142f)], new[] { 8, 9 }.Select(i => (screen.Image("reserve_frame", i).X, screen.Image("reserve_frame", i).Y)));
            // Those waiting have no bar.
            Assert.False(screen.Has("enemy_bar", 4));
            Assert.Equal((245 + right, 170 + foot, 60, 60), screen.Image("radar"));
            Assert.Equal((16 + right / 2, 180 + foot, 288, 48), screen.Box("log"));
            Assert.Equal((26 + right / 2, 186 + foot, 40, 40), screen.Image("speaker"));
            Assert.Equal((76f + right / 2, 190f + foot), (screen.Of("line").Inside.Left, screen.Of("line").Inside.Top));
        }
    }

    /// <summary>Slow at both ends, and straight there. One given another place on its way goes on from where it had come to.</summary>
    [Fact]
    public void APortraitSlidesFromTheMiddleIntoItsFrameOverASecond()
    {
        var screen = new Screen(Set, Frame(1, 5));
        Assert.Equal((160, 120, 40, 40), screen.Image("party_portrait", 0));
        screen.Step(30);
        Assert.Equal((217, 70, 31.5f, 31.5f), screen.Image("party_portrait", 0));
        var (joiner, fallen) = (screen.Image("enemy_portrait", 4), screen.Image("enemy_portrait", 1));
        // The reserve takes the place of the second, which goes to the reserve's.
        screen.Gui = Change(Change(screen.Gui, 5, p => p with { State = PortraitState.Enemy, Moves = [.. p.Moves, new(new(false, 1), 30)] }), 2, p => p with { State = PortraitState.Gone, DownAt = 30, Moves = [.. p.Moves, new(new(false, 4), 30)] });
        screen.Run.Update();
        screen.Step(1);
        Assert.InRange(screen.Image("enemy_portrait", 1).X, joiner.X - 5, joiner.X + 1);
        Assert.InRange(screen.Image("enemy_portrait", 4).Y, fallen.Y - 5, fallen.Y + 5);
        // Whoever comes on is drawn over the one they cross.
        Assert.Equal([4, 1], screen.Run.Pieces.Where(p => p.Element == "enemy_portrait" && p.Row is 1 or 4).Select(p => p.Row));
        screen.Step(29);
        Assert.Equal((274, 20, 23, 23), screen.Image("party_portrait", 0));
        // The skull goes with the portrait it's over, all the way.
        Assert.Equal(screen.Image("enemy_portrait", 4), screen.Image("enemy_skull", 4));
        screen.Step(31);
        Assert.Equal(((23f, 48f, 23f, 23f), (22f, 131f, 11f, 10f), (22f, 131f, 11f, 10f)), (screen.Image("enemy_portrait", 1), screen.Image("enemy_portrait", 4), screen.Image("enemy_skull", 4)));
    }

    [Fact]
    public void ASkullFadesInOverTheDeadAndAnEnemysGuestHasTheirBarOnTheRight()
    {
        var screen = new Screen(Set, Frame(1, 4));
        screen.Step(80);
        screen.Gui = Change(screen.Gui, 2, p => p with { State = PortraitState.Fallen, DownAt = 80, Health = null }) with { Places = new(1, 1, 4) };
        screen.Gui = screen.Gui with { Portraits = [.. screen.Gui.Portraits, new(9, Ids.Entity(1), true, PortraitState.Enemy) { Spare = true, Slot = 9, Moves = [new(new(true, 1), 80)], Health = new(20, 20) }] };
        screen.Run.Update();
        Assert.Equal((0f, false), (screen.Of("enemy_skull", 1).Opacity, screen.Has("enemy_bar", 1)));
        // From the middle, 32 square, and its bar there already.
        Assert.Equal(((160f, 120f, 32f, 32f), 298f), (screen.Image("party_portrait", 1), screen.Box("party_bar", 1).X));
        screen.Step(30);
        Assert.Equal(0.5f, screen.Of("enemy_skull", 1).Opacity);
        screen.Step(40);
        Assert.Equal(((23f, 48f, 23f, 23f), 1f), (screen.Image("enemy_skull", 1), screen.Of("enemy_skull", 1).Opacity));
    }

    /// <summary>A bar fills from its foot, never under a pixel, from green to red by <c>CombatGui.HpColour</c> (<c>0x80085A80</c>).</summary>
    [Theory]
    [InlineData(20, 23, 0, 255)]
    [InlineData(10, 11, 128, 128)]
    [InlineData(1, 1, 242, 13)]
    [InlineData(0, 1, 255, 0)]
    public void ABarIsAsTallAsWhatsLeft(int now, int tall, int red, int green)
    {
        var screen = new Screen(Set, Change(Frame(1, 1), 0, p => p with { Health = new(now, 20) }));
        Assert.Equal((270, 20 + 23 - tall, 3, tall), screen.Box("party_health", 0));
        Assert.Equal(new Rgba((byte)red, (byte)green, 0, 255), screen.Of("party_health", 0).Fill);
    }

    [Theory]
    [InlineData(TargetMarks.AttackCandidate, 0, 200, 0, 150)]
    [InlineData(TargetMarks.AttackCandidate | TargetMarks.SpellCandidate, 200, 0, 0, 150)]
    [InlineData(TargetMarks.AttackCandidate | TargetMarks.AttackSelected, 0, 255, 0, 255)]
    [InlineData(TargetMarks.SpellCandidate | TargetMarks.SpellSelected, 255, 0, 0, 255)]
    [InlineData((TargetMarks)0, 0, 0, 0, 200)]
    public void AFrameIsInTheColourOfWhatAnAimMakesOfThem(TargetMarks marks, byte r, byte g, byte b, byte a) =>
        Assert.Equal(new Rgba(r, g, b, a), new Screen(Set, Change(Frame(1, 1), 0, p => p with { Marks = marks })).Of("party_frame", 0).Tint);

    /// <summary>Half a pixel a unit, up being ahead, held at 20. While a spell is aimed those it wouldn't take are half as solid, and those it would darken and brighten together, near or far.</summary>
    [Fact]
    public void TheRadarsDotsGoByWhoseTheyAreAndWhetherTheyreTaken()
    {
        CombatRadarEntries Radar(bool isAiming) => new(0, Vector3.Zero, Vector2.UnitX, isAiming, 0,
            [new(0, Vector3.Zero, RadarSide.Owner, false), new(1, new(10, 0, -4), RadarSide.Party, false), new(2, new(100, 0, 0), RadarSide.Others, true), new(3, new(-20, 0, 0), RadarSide.Others, true)]);
        foreach (var isAiming in new[] { false, true })
        {
            var passed = isAiming ? 0.5f : 1;
            var screen = new Screen(Set, Frame(1, 1, Radar(isAiming)));
            Assert.Equal([(274, 199, new Rgba(150, 150, 0, 164), passed), (272, 194, new(0, 150, 0, 164), passed), (274, 179, new(150, 0, 0, 164), 1), (274, 209, new(150, 0, 0, 164), 1)],
                Enumerable.Range(0, 4).Select(i => screen.Of("dot", i)).Select(d => (d.Box.Left, d.Box.Top, d.Fill!.Value, d.Opacity)));
            Assert.Equal(isAiming ? [2, 3] : [], screen.Run.Pieces.Where(p => p.Element == "dot_taken").Select(p => p.Row));
        }
        var throbs = new Screen(Set, Frame(1, 1, Radar(true)));
        var layouts = throbs.Run.Layouts;
        foreach (var dark in new[] { 0, 0.5f, 1, 0.5f, 0 })
        {
            Assert.Equal((dark, dark), (throbs.Of("dot_taken", 2).Opacity, throbs.Of("dot_taken", 3).Opacity));
            Assert.Equal(throbs.Box("dot", 2), throbs.Box("dot_taken", 2));
            throbs.Step(38);
        }
        Assert.Equal(layouts, throbs.Run.Layouts);
    }

    // ---- The held menus ------------------------------------------------------------------------------------------------------

    private (CombatMenu Menu, MenuRun Run, Action<int> Step) Hold(bool isItems, int rows, int cursor = -1)
    {
        var clock = new MenuClock();
        // The flask is 16 square, and the lute 10.
        var menu = new CombatMenu(isItems, [.. Enumerable.Range(0, rows).Select(i => new CombatMenuRow(isItems ? CombatMenuChoice.Potion : CombatMenuChoice.Spell, $"row {i}", isItems ? CombatMenu.PotionIcon : null))], null, cursor);
        var model = new BattleMenuModel(clock);
        model.Show(menu);
        var run = new MenuRun(Set, model);
        run.Update();
        return (menu, run, ticks =>
        {
            for (var i = 0; i < ticks; i++)
            {
                clock.Step();
                run.Update();
            }
        });
    }

    private static MenuDrawn Of(MenuRun run, string element, int row = -1) => run.DrawnOf(run.Pieces.ToList().FindIndex(p => p.Element == element && (row < 0 || p.Row == row)));

    /// <summary>C-down's rows are 14 apart, as the capture has them, the text at the top of each, and the eighth is below the list, which is 95 tall in the middle of the screen. C-up's are 19, their text 3 down, and five are in sight.</summary>
    [Fact]
    public void TheRowsAreInTheMiddleOfTheScreenWithNothingOfTheNext()
    {
        var (_, spells, _) = Hold(false, 8);
        Assert.Equal((90f, 72f, 230f, 167f), Of(spells, "menu").Box is var b ? (b.Left, b.Top, b.Right, b.Bottom) : default);
        Assert.Equal([.. Enumerable.Range(0, 7).Select(i => (105f, 72f + 14 * i))], spells.Pieces.Index().Where(p => p.Item.Element == "name").Take(7).Select(p => (spells.DrawnOf(p.Index).Inside.Left, spells.DrawnOf(p.Index).Inside.Top)));
        var (_, items, step) = Hold(true, 5);
        step(20);
        Assert.Equal([.. Enumerable.Range(0, 5).Select(i => (111f, 77f + 19 * i))], items.Pieces.Index().Where(p => p.Item.Element == "name").Select(p => (items.DrawnOf(p.Index).Inside.Left, items.DrawnOf(p.Index).Inside.Top)));
        Assert.Equal((90f, 74f, 74f, 166f, 0f, 0f), (Of(items, "picture", 0).Image.Left, Of(items, "picture", 0).Image.Top, Of(items, "menu").Box.Top, Of(items, "menu").Box.Bottom, Of(items, "above").Opacity, Of(items, "below").Opacity));
        foreach (var (isItems, rows) in new[] { (false, 7), (true, 5) })
        {
            var (_, more, _) = Hold(isItems, 9);
            Assert.Equal((167f, 167f), (Of(more, "menu").Box.Bottom, Of(more, "name", rows - 1).ClipInside!.Value.Bottom));
            Assert.All(more.Pieces.Index().Where(p => p.Item.Row >= rows).Select(p => more.DrawnOf(p.Index)), d => Assert.True(d.Box.Top >= 167));
            Assert.Equal((rows - 1, null), (more.RowAt(110, 163)?.Row, more.RowAt(110, 167)?.Row));
        }
        Assert.Equal((100f, 139f), Of(Hold(false, 3).Run, "menu").Box is var few ? (few.Top, few.Bottom) : default);
    }

    /// <summary>Every spell's and every potion's name has room.</summary>
    [Fact]
    public void EveryNameFits()
    {
        var font = TextLayout.Main(Set);
        var names = Set.All<SpellRecord>(RecordTypes.Spell).Select(s => s.Name).Concat(Set.All<ItemRecord>(RecordTypes.Item).Where(i => i.Name.Contains("Potion", StringComparison.Ordinal)).Select(i => i.Name));
        Assert.All(names, n => Assert.True(21 + font.Width(n) <= 140, n));
    }

    /// <summary>The arrows come and go in 13 ticks, 9 left of the list, and the last row stops at its foot.</summary>
    [Fact]
    public void TheListGoesAfterTheCursorWithAnArrowForMore()
    {
        var (menu, run, step) = Hold(false, 8);
        Assert.Equal((0f, 0f), (Of(run, "above").Opacity, Of(run, "below").Opacity));
        step(13);
        Assert.Equal((0f, 1f), (Of(run, "above").Opacity, Of(run, "below").Opacity));
        Assert.Equal((81f, 62f, 81f, 169f), (Of(run, "above").Image.Left, Of(run, "above").Image.Top, Of(run, "below").Image.Left, Of(run, "below").Image.Top));
        menu.Move(-1);
        step(13);
        Assert.Equal((1f, 0f, 156f), (Of(run, "above").Opacity, Of(run, "below").Opacity, Of(run, "name", 7).Inside.Top));
        // One that opens far down is there at once.
        var (_, far, _) = Hold(false, 10, cursor: 9);
        Assert.Equal(156f, Of(far, "name", 9).Inside.Top);
    }

    /// <summary>One that's held up again begins at its top, wherever the last was left.</summary>
    [Fact]
    public void AMenuHeldUpAgainBeginsAtItsTop()
    {
        var clock = new MenuClock();
        var model = new BattleMenuModel(clock);
        var run = new MenuRun(Set, model);
        CombatMenu Open(int cursor) => new(true, [.. Enumerable.Range(0, 9).Select(i => new CombatMenuRow(CombatMenuChoice.Potion, $"row {i}", CombatMenu.PotionIcon))], null, cursor);
        model.Show(Open(8));
        run.Update();
        Assert.True(Of(run, "name", 8).Inside.Top < 167);
        model.Show(null);
        clock.Step();
        run.Update();
        model.Show(Open(4));
        run.Update();
        Assert.Equal((75f, 151f), (Of(run, "name", 0).Inside.Top, Of(run, "name", 4).Inside.Top));
    }

    /// <summary>The wheel turns the list a row at a time and has the cursor go along, as letting the button go chooses its row.</summary>
    [Fact]
    public void TheWheelBringsTheCursorAlongAndAPointIsTheRowUnderIt()
    {
        var (menu, run, step) = Hold(false, 10);
        Wheel(2);
        step(8);
        Assert.Equal((2, 72f), (menu.Cursor, Of(run, "name", 2).Inside.Top));
        Assert.Equal((2, 2, 3), (run.RowAt(90, 72)!.Value.Row, run.RowAt(90, 85)!.Value.Row, run.RowAt(149, 86)!.Value.Row));
        Assert.Null(run.RowAt(89, 72));
        var (_, few, _) = Hold(false, 3);
        Assert.Equal((2, null), (few.RowAt(110, 138)!.Value.Row, few.RowAt(110, 139)?.Row));
        Wheel(10);
        step(8);
        Assert.Equal((156f, true), (Of(run, "name", 9).Inside.Top, menu.Cursor >= 3));

        void Wheel(int notches)
        {
            Assert.True(run.Turn(MenuModels.HeldRows, notches, out var carried));
            if (carried is var (list, row))
            {
                run.Hold(list, row);
                menu.Point(row);
            }
        }
    }

    /// <summary>A list that's on its way is there in 8 ticks however far it goes, slowing down, and the pointer is on whichever row is drawn under it, as letting the button go would choose that.</summary>
    [Fact]
    public void APointOnAListThatsStillScrollingIsTheRowDrawnThere()
    {
        var (menu, run, step) = Hold(true, 10);
        Assert.True(run.Turn(MenuModels.HeldRows, 3, out var carried));
        run.Hold(MenuModels.HeldRows, carried!.Value.Row);
        menu.Point(carried.Value.Row);
        // Three rows of 19, from where the first is at 72.
        List<float> firsts = [72];
        for (var tick = 1; tick <= 10; tick++)
        {
            step(1);
            var on = run.RowAt(110, 100)!.Value.Row;
            var top = Of(run, "picture", on).Image.Top;
            Assert.InRange(top, 100 - 19, 100);
            firsts.Add(top - 19 * on);
            Assert.Equal(tick >= 8, firsts[^1] == 72 - 3 * 19);
        }
        var steps = firsts.Zip(firsts.Skip(1), (a, b) => a - b).ToList();
        Assert.All(steps.Zip(steps.Skip(1)), s => Assert.True(s.Second <= s.First + 1, string.Join(' ', steps)));
    }

    /// <summary>A notch passes a row that has only the space before it in sight, and with nowhere to go still has the cursor back in sight.</summary>
    [Fact]
    public void ANotchIsAWholeRowAndHasTheCursorBackInSight()
    {
        var (menu, run, step) = Hold(true, 10);
        for (var i = 0; i < 6; i++)
            menu.Move(1);
        step(8);
        // The third's foot is where the list begins.
        Assert.Equal(75f, Of(run, "picture", 2).Image.Top);
        Assert.True(run.Turn(MenuModels.HeldRows, 1, out _));
        step(8);
        Assert.Equal(72f, Of(run, "picture", 3).Image.Top);
        Assert.True(run.Turn(MenuModels.HeldRows, 9, out _));
        step(20);
        run.Hold(MenuModels.HeldRows, 0);
        menu.Point(0);
        step(1);
        Assert.True(run.Turn(MenuModels.HeldRows, 1, out var carried));
        Assert.Equal(5, carried?.Row);
    }

    [Fact]
    public void ARowIsInTheColourOfWhatItIsAndTheCursorsComesToItFromGrey()
    {
        var (_, run, step) = Hold(false, 3);
        Rgba Colour(int row) => run.ColorOf(run.Pieces.First(p => p.Element == "name" && p.Row == row));
        Assert.Equal((new Rgba(100, 100, 100, 100), new Rgba(225, 80, 80, 225)), (Colour(0), Colour(1)));
        step(19);
        Assert.Equal((new Rgba(225, 80, 80, 225), new Rgba(225, 80, 80, 225)), (Colour(0), Colour(1)));
        step(19);
        Assert.Equal(new Rgba(100, 100, 100, 100), Colour(0));
    }
}
