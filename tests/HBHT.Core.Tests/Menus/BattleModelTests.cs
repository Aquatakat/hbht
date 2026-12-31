using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests.Menus;

/// <summary>What a battle's menus are told (docs/systems/menu-models.md#battle), from what the battle screen says on the tick that's drawn.</summary>
public sealed class BattleModelTests
{
    private static CombatPortrait Portrait(int index, CombatPlace place, PortraitState state, int? slot = null) =>
        new(index, Ids.Entity(index), place.Party, state) { Slot = slot, Moves = [new(place, 0)], Health = state is PortraitState.Party or PortraitState.Enemy ? new(5, 20) : null };

    /// <summary>A member, an enemy's guest in the spare place, an enemy on the field and one in reserve.</summary>
    private static CombatGuiFrame Frame(int ticks = 1) => new(ticks, "A line", Ids.Entity(0), new(1, 1, 5),
    [
        Portrait(0, new(true, 0), PortraitState.Party, 0), Portrait(1, new(true, 1), PortraitState.Enemy, 9) with { Spare = true }, Portrait(2, new(false, 0), PortraitState.Enemy, 4), Portrait(3, new(false, 4), PortraitState.Waiting),
    ], null);

    private sealed class Drawn(CombatGuiFrame frame)
    {
        public CombatGuiFrame Gui { get; set; } = frame;
        public CombatState State { get; set; }
        public int? Turn { get; set; }
        public int Ticks { get; set; } = 10;
        public BattleModel Model => field ??= new(null, () => new(Gui, State, Turn), () => Ticks);
    }

    private static T Of<T>(BattleModel model, string list, int row, string name) => (T)model.Value(list, row, name)!;

    [Fact]
    public void EveryPlaceSaysWhoHasItAndHowTheyStand()
    {
        var drawn = new Drawn(Frame()) { Turn = 4 };
        var model = drawn.Model;
        Assert.Equal((1, 9), (model.Version, model.ShownFrom));
        Assert.Equal((2, 5, 0), (model.Rows(MenuModels.Party), model.Rows(MenuModels.Enemies), model.Rows(MenuModels.Bodies)));
        Assert.Equal([(0, false, false), (1, true, true)], Enumerable.Range(0, 2).Select(i =>
            (Of<int>(model, MenuModels.Party, i, MenuModels.FighterKey), Of<bool>(model, MenuModels.Party, i, MenuModels.FighterGuest), Of<bool>(model, MenuModels.Party, i, MenuModels.FighterHostile))));
        // The enemies' second to fourth places have no one, and keys that are no portrait's.
        Assert.Equal([(2, true, true, true, 0.25f), (-2, false, false, false, 0), (-3, false, false, false, 0), (-4, false, false, false, 0), (3, true, false, false, 0)], Enumerable.Range(0, 5).Select(i =>
            (Of<int>(model, MenuModels.Enemies, i, MenuModels.FighterKey), Of<bool>(model, MenuModels.Enemies, i, MenuModels.MemberThere), Of<bool>(model, MenuModels.Enemies, i, MenuModels.FighterFighting),
                Of<bool>(model, MenuModels.Enemies, i, MenuModels.FighterTurn), Of<float>(model, MenuModels.Enemies, i, MenuModels.MemberHealth))));
        Assert.Equal((5, 20), (Of<int>(model, MenuModels.Enemies, 0, MenuModels.HiddenHealthNow), Of<int>(model, MenuModels.Enemies, 0, MenuModels.HiddenHealthMost)));
        Assert.Equal([false, false, false, false, true], Enumerable.Range(0, 5).Select(i => Of<bool>(model, MenuModels.Enemies, i, MenuModels.FighterReserve)));
        Assert.Equal(("A line", true, "Nothing", 0), (model.Value(MenuModels.Line), model.Value(MenuModels.Speaking), model.Value(MenuModels.Aiming), model.Value(MenuModels.Targets)));
    }

    /// <summary>The menu is laid out again only for what's other than it was, whichever frame says it, and how long someone has been down goes on by itself.</summary>
    [Fact]
    public void ItsVersionGoesUpOnlyAsWhatItSaysChanges()
    {
        var drawn = new Drawn(Frame());
        var model = drawn.Model;
        Assert.Equal((1, 1), (model.Version, model.Version));
        drawn.Gui = Frame(2);
        Assert.Equal(1, model.Version);
        drawn.Gui = Change(Frame(30), 2, p => p with { State = PortraitState.Fallen, DownAt = 25, Fled = true, Health = null });
        Assert.Equal((2, 5f, "Fleeing", false), (model.Version, model.Moving(MenuModels.Enemies, 0, MenuModels.FighterDownFor), Of<string>(model, MenuModels.Enemies, 0, MenuModels.FighterMark), Of<bool>(model, MenuModels.Enemies, 0, MenuModels.FighterFighting)));
        drawn.Gui = Change(Frame(31), 2, p => p with { State = PortraitState.Fallen, DownAt = 25, Fled = true, Health = null });
        Assert.Equal((2, 6f), (model.Version, model.Moving(MenuModels.Enemies, 0, MenuModels.FighterDownFor)));
        // Fallen by their own body's tick, and in play by the screen's.
        drawn.Gui = Change(Frame(32), 2, p => p with { DownAt = 25, Health = null });
        Assert.Equal((3, true, false), (model.Version, Of<bool>(model, MenuModels.Enemies, 0, MenuModels.FighterDown), Of<bool>(model, MenuModels.Enemies, 0, MenuModels.FighterFighting)));
        drawn.State = CombatState.TargetThrown;
        drawn.Gui = Frame(33);
        Assert.Equal((4, "Throw"), (model.Version, model.Value(MenuModels.Aiming)));
    }

    private static CombatGuiFrame Change(CombatGuiFrame frame, int index, Func<CombatPortrait, CombatPortrait> to) => frame with { Portraits = [.. frame.Portraits.Select(p => p.Index == index ? to(p) : p)] };

    /// <summary>The marks go over one another as 1.0's colours do, and the first who's aimed at is the target.</summary>
    [Fact]
    public void WhatMarksSomeoneIsTheLastOfThoseThatAreSo()
    {
        foreach (var (marks, isFleeing, mark, targets) in new (TargetMarks, bool, string, int)[]
        {
            (0, false, "Nothing", 0), (0, true, "Fleeing", 0), (TargetMarks.AttackCandidate, true, "CanAttack", 0), (TargetMarks.AttackCandidate | TargetMarks.SpellCandidate, false, "CanCast", 0),
            (TargetMarks.AttackCandidate | TargetMarks.AttackSelected | TargetMarks.SpellCandidate, false, "Attacked", 1), ((TargetMarks)15, true, "Cast", 1),
        })
        {
            var model = new Drawn(Change(Frame(), 2, p => p with { Marks = marks, Fleeing = isFleeing })).Model;
            Assert.Equal(1, model.Version);
            Assert.Equal((mark, targets, targets * 0.25f), (Of<string>(model, MenuModels.Enemies, 0, MenuModels.FighterMark), model.Value(MenuModels.Targets), model.Value(MenuModels.TargetHealth)));
        }
    }

    /// <summary>Looking along +X, what's along +X is ahead and what's along +Z is to the right; looking north, north is ahead and east to the right.</summary>
    [Fact]
    public void TheRadarSaysWhichWayAndHowFarEveryoneIs()
    {
        var drawn = new Drawn(Frame() with { Radar = Radar(Vector2.UnitX, false) });
        var model = drawn.Model;
        Assert.Equal(1, model.Version);
        Assert.Equal([("Middle", "Unaimed", 0, 0), ("Party", "Unaimed", 0, 10), ("Others", "Unaimed", 90, 100)], Bodies());
        drawn.Gui = Frame(2) with { Radar = Radar(-Vector2.UnitY, false) };
        Assert.Equal([("Middle", "Unaimed", 0, 0), ("Party", "Unaimed", 90, 10), ("Others", "Unaimed", 180, 100)], Bodies());
        Assert.Equal(1, model.Version);
        drawn.Gui = Frame(3) with { Radar = Radar(Vector2.UnitX, true) };
        Assert.Equal(2, model.Version);
        Assert.Equal(["Passed", "Passed", "Taken"], Bodies().Select(b => b.Item2));

        IEnumerable<(string, string, int, int)> Bodies()
        {
            _ = model.Version;
            return Enumerable.Range(0, 3).Select(i => (Of<string>(model, MenuModels.Bodies, i, MenuModels.BodySide), Of<string>(model, MenuModels.Bodies, i, MenuModels.BodyAimedAt),
                (int)MathF.Round(Math.Abs(model.Moving(MenuModels.Bodies, i, MenuModels.BodyBearing))), (int)MathF.Round(model.Moving(MenuModels.Bodies, i, MenuModels.BodyDistance)))).ToList();
        }

        static CombatRadarEntries Radar(Vector2 look, bool isAiming) => new(0, Vector3.Zero, look, isAiming, 0,
            [new(0, Vector3.Zero, RadarSide.Owner, false), new(1, new(10, 0, 0), RadarSide.Party, false), new(4, new(0, 0, 100), RadarSide.Others, true)]);
    }

    [Fact]
    public void AHeldMenusKindsAreAllThatItsRowsCanBe() => Assert.Equal(Enum.GetNames<CombatMenuChoice>(), MenuModels.HeldKinds);

    [Fact]
    public void AHeldMenuIsUpFromWhenItsButtonWasPressedAndThereStillAsItGoes()
    {
        var clock = new MenuClock();
        var model = new BattleMenuModel(clock);
        Assert.Equal((0, false), (model.Version, model.Shown));
        for (var i = 0; i < 5; i++)
            clock.Step();
        var menu = new CombatMenu(true, [new(CombatMenuChoice.Potion, "One", null), new(CombatMenuChoice.ItemSpell, "Two", null)], null);
        menu.Tick();
        model.Show(menu);
        Assert.Equal((1, true, 4, 4, 2, 0), (model.Version, model.Shown, model.ShownFrom, model.StartedFrom, model.Rows(MenuModels.HeldRows), model.Cursor(MenuModels.HeldRows)));
        Assert.Equal((true, "Two", "ItemSpell", 2), (model.Value(MenuModels.HeldItems), model.Value(MenuModels.HeldRows, 1, MenuModels.HeldText), model.Value(MenuModels.HeldRows, 1, MenuModels.HeldKind), model.Value(MenuModels.HeldRows, 1, MenuModels.HeldNumber)));
        menu.Move(1);
        Assert.Equal((2, 1), (model.Version, model.Cursor(MenuModels.HeldRows)));
        model.Show(null);
        Assert.Equal((false, 5, 2), (model.Shown, model.ShownFrom, model.Rows(MenuModels.HeldRows)));
        // One with nothing in it is a popup's to say.
        model.Show(new CombatMenu(false, [], "Nothing"));
        Assert.False(model.Shown);
    }
}
